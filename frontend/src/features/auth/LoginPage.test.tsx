import { screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

import { findAlert } from '../../test/alerts';
import { findFieldMessages } from '../../test/fieldMessages';
import { EMPLOYEE_ME, mockApi } from '../../test/mockApi';
import { renderRoute } from '../../test/renderRoute';

describe('LoginPage', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('shows Turkish field errors when submitted empty', async () => {
    mockApi({ 'GET /api/v1/auth/me': { status: 401, body: { code: 'auth.unauthenticated' } } });
    const { user } = renderRoute('/login');

    await user.click(await screen.findByRole('button', { name: 'Giriş yap' }));

    expect(await findFieldMessages('Bu alan zorunludur.')).toHaveLength(2);
  });

  it('shows the uniform error for wrong credentials', async () => {
    mockApi({
      'GET /api/v1/auth/me': { status: 401, body: { code: 'auth.unauthenticated' } },
      'POST /api/v1/auth/login': { status: 401, body: { code: 'auth.invalid_credentials' } },
    });
    const { user } = renderRoute('/login');

    await user.type(await screen.findByLabelText('E-posta'), 'ayse@example.com');
    await user.type(screen.getByLabelText('Şifre'), 'wrong-password-1');
    await user.click(screen.getByRole('button', { name: 'Giriş yap' }));

    expect(await findAlert('E-posta veya şifre hatalı.')).toBeInTheDocument();
  });

  it('ignores a protocol-relative redirect target', async () => {
    let signedIn = false;
    const mock = mockApi({ 'POST /api/v1/auth/login': () => { signedIn = true; return { status: 200, body: { mustChangePassword: false } }; } });
    mock.set('GET /api/v1/auth/me', () => (signedIn ? { status: 200, body: EMPLOYEE_ME } : { status: 401, body: { code: 'auth.unauthenticated' } }));
    const { user, router } = renderRoute({ pathname: '/login', state: { from: '//evil.example/steal' } });

    await user.type(await screen.findByLabelText('E-posta'), 'ayse@example.com');
    await user.type(screen.getByLabelText('Şifre'), 'Correct-pass-1');
    await user.click(screen.getByRole('button', { name: 'Giriş yap' }));

    expect(await screen.findByRole('heading', { name: 'Merhaba, Ayşe' })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe('/');
  });

  it('signs in and goes to the page the user asked for', async () => {
    let signedIn = false;
    const mock = mockApi({ 'POST /api/v1/auth/login': () => { signedIn = true; return { status: 200, body: { mustChangePassword: false } }; } });
    mock.set('GET /api/v1/auth/me', () => (signedIn ? { status: 200, body: EMPLOYEE_ME } : { status: 401, body: { code: 'auth.unauthenticated' } }));
    const { user, router } = renderRoute('/profile');

    await user.type(await screen.findByLabelText('E-posta'), 'ayse@example.com');
    await user.type(screen.getByLabelText('Şifre'), 'Correct-pass-1');
    await user.click(screen.getByRole('button', { name: 'Giriş yap' }));

    expect(await screen.findByRole('heading', { name: 'Profilim' })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe('/profile');
  });

  describe('identity providers', () => {
    const anonymous = { 'GET /api/v1/auth/me': { status: 401, body: { code: 'auth.unauthenticated' } } };
    const LOCAL = { id: 'p-local', type: 'local', displayName: 'Yerel' };
    const LDAP = { id: 'p-ldap', type: 'ldap', displayName: 'Merkez dizini' };
    const ENTRA = { id: 'p-entra', type: 'entra', displayName: 'Microsoft' };
    const OIDC = { id: 'p-oidc', type: 'oidc', displayName: 'Keycloak' };
    const providers = (...body: unknown[]) => ({ ...anonymous, 'GET /api/v1/auth/providers': { status: 200, body } });
    const route = (kind: string, ...list: unknown[]) => ({ 'POST /api/v1/auth/route': { status: 200, body: { kind, providers: list } } });

    const stubNavigation = () => {
      const assign = vi.fn();
      vi.stubGlobal('location', { ...window.location, origin: window.location.origin, href: window.location.href, assign });
      return assign;
    };
    const enterName = async (user: ReturnType<typeof renderRoute>['user'], name: string) => {
      await user.type(await screen.findByLabelText('E-posta veya kullanıcı adı'), name);
      await user.click(screen.getByRole('button', { name: 'Devam' }));
    };

    it('asks for the user name and password at once when LDAP is the only provider', async () => {
      let posted: unknown;
      mockApi({
        ...providers(LDAP),
        'POST /api/v1/auth/login/ldap': async (request: Request) => {
          posted = await request.json();
          return { status: 401, body: { code: 'auth.invalid_credentials' } };
        },
      });
      const { user } = renderRoute('/login');
      await user.type(await screen.findByLabelText('Kullanıcı adı veya e-posta'), 'ahmet.yilmaz');
      await user.type(screen.getByLabelText('Şifre'), 'AdŞifresi-2026');
      await user.click(screen.getByRole('button', { name: 'Giriş yap' }));
      await waitFor(() => expect(posted).toEqual({ providerId: 'p-ldap', identifier: 'ahmet.yilmaz', password: 'AdŞifresi-2026' }));
      expect(await findAlert('Kullanıcı adı veya şifre hatalı.')).toBeInTheDocument();
      expect(screen.queryByRole('link', { name: 'Şifremi unuttum' })).not.toBeInTheDocument();
    });

    it('offers only the button of a single external provider, with a local admin form behind a link', async () => {
      let posted = false;
      mockApi({
        ...providers(ENTRA),
        'POST /api/v1/auth/login': () => {
          posted = true;
          return { status: 401, body: { code: 'auth.invalid_credentials' } };
        },
      });
      const { user } = renderRoute('/login');
      expect(await screen.findByRole('button', { name: 'Microsoft ile giriş yap' })).toBeInTheDocument();
      expect(screen.queryByLabelText('E-posta')).not.toBeInTheDocument();

      await user.click(screen.getByRole('button', { name: 'Yerel yönetici girişi' }));
      await user.type(await screen.findByLabelText('E-posta'), 'yonetici@sirket.com');
      await user.type(screen.getByLabelText('Şifre'), 'Test-password-2026');
      await user.click(screen.getByRole('button', { name: 'Giriş yap' }));
      await waitFor(() => expect(posted).toBe(true));
    });

    it('asks for the name first with several providers and goes to the one of the domain', async () => {
      const assign = stubNavigation();
      const mock = mockApi({ ...providers(LOCAL, ENTRA), ...route('provider', ENTRA) });
      const { user } = renderRoute('/login');
      await enterName(user, 'ayse@sirket.com');
      await waitFor(() => expect(assign).toHaveBeenCalledWith('/api/v1/auth/oidc/p-entra/start'));
      const call = mock.calls.find((request) => request.url.endsWith('/auth/route'));
      expect(await call?.json()).toEqual({ identifier: 'ayse@sirket.com' });
    });

    it('names the authorised alternatives of a domain and starts nothing by itself', async () => {
      const assign = stubNavigation();
      mockApi({ ...providers(ENTRA, OIDC), ...route('provider', ENTRA, OIDC) });
      const { user } = renderRoute('/login');
      await enterName(user, 'ayse@sirket.com');
      expect(await screen.findByRole('button', { name: 'Microsoft ile giriş yap' })).toBeInTheDocument();
      expect(assign).not.toHaveBeenCalled();
      await user.click(screen.getByRole('button', { name: 'Keycloak ile giriş yap' }));
      expect(assign).toHaveBeenCalledWith('/api/v1/auth/oidc/p-oidc/start');
    });

    it('lets the user pick when the name does not decide, and keeps the typed name', async () => {
      mockApi({ ...providers(LOCAL, LDAP), ...route('choice', LOCAL, LDAP) });
      const { user } = renderRoute('/login');
      await enterName(user, 'ahmet.yilmaz');
      expect(screen.queryByLabelText('Şifre')).not.toBeInTheDocument();
      await user.click(await screen.findByRole('button', { name: 'Merkez dizini ile giriş yap' }));
      expect(await screen.findByLabelText('Kullanıcı adı veya e-posta')).toHaveValue('ahmet.yilmaz');
      expect(screen.getByLabelText('Şifre')).toBeInTheDocument();

      await user.click(screen.getByRole('button', { name: 'Başka bir hesap kullan' }));
      expect(await screen.findByLabelText('E-posta veya kullanıcı adı')).toHaveValue('');
    });

    it('says so when no provider can sign the name in', async () => {
      mockApi({ ...providers(ENTRA, OIDC), ...route('none') });
      const { user } = renderRoute('/login');
      await enterName(user, 'biri@baska.com');
      expect(await screen.findByText('Bu hesap için açık bir giriş yöntemi yok. IT ekibinize başvurun.')).toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'Yerel yönetici girişi' })).toBeInTheDocument();
    });

    it('says why an external sign-in came back refused', async () => {
      mockApi(providers(ENTRA));
      renderRoute('/login?error=sso');
      expect(await screen.findByText('Şirket hesabıyla giriş yapılamadı. Hesabınızın yetkili olduğundan emin olun.')).toBeInTheDocument();
    });

    it('keeps the email form and the forgot-password link when only local sign-in is open', async () => {
      mockApi(providers(LOCAL));
      renderRoute('/login');
      expect(await screen.findByLabelText('E-posta')).toBeInTheDocument();
      expect(screen.getByRole('link', { name: 'Şifremi unuttum' })).toBeInTheDocument();
      expect(screen.queryByRole('button', { name: 'Yerel yönetici girişi' })).not.toBeInTheDocument();
    });
  });
});
