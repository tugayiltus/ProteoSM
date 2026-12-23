import { cleanup, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

import { ENTRA_PROVIDER, LDAP_PROVIDER, LOCAL_PROVIDER } from '../../../test/authProviderData';
import { ADMIN_ME, mockApi, type MockRoutes } from '../../../test/mockApi';
import { renderRoute } from '../../../test/renderRoute';
import { chooseOption } from '../../../test/select';
import { stubPhoneViewport } from '../../../test/viewport';

const PATH = '/admin/identity-providers';
const API = '/api/v1/admin/auth-providers';
const ALL = [LOCAL_PROVIDER, LDAP_PROVIDER, ENTRA_PROVIDER];

const setup = (extra: MockRoutes = {}) =>
  mockApi({
    'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME },
    [`GET ${API}`]: { status: 200, body: ALL },
    ...extra,
  });

const region = async (name: string) => within(await screen.findByRole('region', { name }));

describe('IdentityProviderPage', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('never shows a stored secret and saves without one when nothing is typed', async () => {
    let body: { version?: number; settings?: Record<string, unknown> } = {};
    setup({
      [`PUT ${API}/p-entra/entra`]: async (request) => {
        body = (await request.json()) as typeof body;
        return { status: 200, body: { ...ENTRA_PROVIDER, version: 8 } };
      },
    });
    const { user } = renderRoute(`${PATH}/p-entra`);

    const settings = await region('Bağlantı ayarları');
    expect(settings.getByLabelText(/^İstemci sırrı/)).toHaveValue('');
    expect(settings.getByText('Kayıtlı. Değiştirmek için yeni değeri yazın.')).toBeInTheDocument();
    await user.clear(settings.getByLabelText(/^Uygulama \(Client\) ID/));
    await user.type(settings.getByLabelText(/^Uygulama \(Client\) ID/), 'istemci-2');
    await user.click(settings.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => expect(body.settings?.clientId).toBe('istemci-2'));
    expect(body.settings?.clientSecret).toBeNull();
    expect(body.version).toBe(7);
  });

  it('shows the redirect address with a copy button', async () => {
    setup();
    renderRoute(`${PATH}/p-entra`);
    const settings = await region('Bağlantı ayarları');
    expect(settings.getByDisplayValue('https://itsm.sirket.com/api/v1/auth/oidc/p-entra/callback')).toBeInTheDocument();
    expect(settings.getByRole('button', { name: 'Kopyala' })).toBeInTheDocument();
  });

  it('puts the copy button under the redirect field on phones, beside it on wide screens', async () => {
    const rowOf = async () => (await region('Bağlantı ayarları')).getByRole('button', { name: 'Kopyala' }).parentElement;
    setup();
    renderRoute(`${PATH}/p-entra`);
    const wideRow = await rowOf();
    cleanup();
    stubPhoneViewport();
    renderRoute(`${PATH}/p-entra`);
    const phoneRow = await rowOf();
    expect(phoneRow?.className).not.toBe(wideRow?.className);
  });

  it('keeps typed settings when a domain change gives the provider a new version', async () => {
    let version = 7;
    setup({
      [`GET ${API}`]: () => ({ status: 200, body: [LOCAL_PROVIDER, { ...ENTRA_PROVIDER, version }] }),
      [`PUT ${API}/p-entra/domains`]: () => {
        version = 8;
        return { status: 200, body: { ...ENTRA_PROVIDER, version, domains: [{ domain: 'yeni.com', isDefault: true }] } };
      },
    });
    const { user } = renderRoute(`${PATH}/p-entra`);
    const settings = await region('Bağlantı ayarları');
    await user.type(settings.getByLabelText(/^İstemci sırrı/), 'yeni-deger');
    const domains = await region('E-posta alan adları');
    await user.type(domains.getByLabelText('Alan adı'), 'yeni.com');
    await user.click(domains.getByRole('button', { name: 'Ekle' }));
    await user.click(domains.getByRole('button', { name: 'Alan adlarını kaydet' }));
    await waitFor(() => expect(version).toBe(8));
    expect((await region('Bağlantı ayarları')).getByLabelText(/^İstemci sırrı/)).toHaveValue('yeni-deger');
    expect((await region('Durum')).getByRole('button', { name: 'Bağlantıyı test et' })).toHaveAttribute('aria-disabled', 'true');
  });

  it('shows the test result in Turkish and keeps an untested provider closed', async () => {
    setup({ [`POST ${API}/p-entra/test`]: { status: 200, body: { ok: false, errorCode: 'auth.entra_secret_invalid', secretConfirmed: false } } });
    const { user } = renderRoute(`${PATH}/p-entra`);

    const state = await region('Durum');
    expect(state.getByRole('button', { name: 'Aç' })).toHaveAttribute('aria-disabled', 'true');
    await user.click(state.getByRole('button', { name: 'Bağlantıyı test et' }));
    expect(await state.findByText('İstemci sırrı (Client secret) hatalı veya süresi dolmuş.')).toBeInTheDocument();
  });

  it('does not claim that the client secret was checked when the provider could not say so', async () => {
    setup({ [`POST ${API}/p-entra/test`]: { status: 200, body: { ok: true, errorCode: null, secretConfirmed: false } } });
    const { user } = renderRoute(`${PATH}/p-entra`);
    await user.click((await region('Durum')).getByRole('button', { name: 'Bağlantıyı test et' }));
    expect(await screen.findByText(/İstemci sırrı bu testle doğrulanamadı/)).toBeInTheDocument();
  });

  it('adds a second LDAP server', async () => {
    let body: { settings?: { servers?: unknown } } = {};
    setup({
      [`PUT ${API}/p-ldap/ldap`]: async (request) => {
        body = (await request.json()) as typeof body;
        return { status: 200, body: { ...LDAP_PROVIDER, version: 8 } };
      },
    });
    const { user } = renderRoute(`${PATH}/p-ldap`);

    const settings = await region('Bağlantı ayarları');
    await user.click(settings.getByRole('button', { name: 'Sunucu ekle' }));
    await user.type(settings.getByLabelText(/^Sunucu 2/), 'dc2.sirket.local');
    await user.click(settings.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() =>
      expect(body.settings?.servers).toEqual([
        { host: 'dc1.sirket.local', port: 636 },
        { host: 'dc2.sirket.local', port: 636 },
      ]),
    );
  });

  it('asks for the MFA confirmation before a second provider of a domain is authorised', async () => {
    const bodies: unknown[] = [];
    setup({
      [`PUT ${API}/p-entra/domains`]: async (request) => {
        bodies.push(await request.json());
        return { status: 200, body: { ...ENTRA_PROVIDER, version: 8, domains: [{ domain: 'sirket.com', isDefault: false }] } };
      },
    });
    const { user } = renderRoute(`${PATH}/p-entra`);

    const domains = await region('E-posta alan adları');
    await user.type(domains.getByLabelText('Alan adı'), 'Sirket.com');
    await user.click(domains.getByRole('button', { name: 'Ekle' }));
    // Another provider is the default already, so the new one starts as an alternative.
    expect(domains.getByRole('checkbox', { name: 'sirket.com için varsayılan' })).not.toBeChecked();
    await user.click(domains.getByRole('button', { name: 'Alan adlarını kaydet' }));

    const dialog = within(await screen.findByRole('dialog'));
    expect(dialog.getByText(/çok adımlı doğrulama/)).toBeInTheDocument();
    expect(bodies).toHaveLength(0);
    await user.click(dialog.getByRole('button', { name: 'Onayla' }));
    await waitFor(() => expect(bodies).toEqual([{ version: 7, domains: [{ domain: 'sirket.com', isDefault: false }], alternativesConfirmed: true, moveDefaults: false }]));
  });

  it('saves a domain that nobody else has without a question', async () => {
    let body: unknown;
    setup({
      [`PUT ${API}/p-entra/domains`]: async (request) => {
        body = await request.json();
        return { status: 200, body: { ...ENTRA_PROVIDER, version: 8 } };
      },
    });
    const { user } = renderRoute(`${PATH}/p-entra`);
    const domains = await region('E-posta alan adları');
    await user.type(domains.getByLabelText('Alan adı'), 'yeni.com');
    await user.click(domains.getByRole('button', { name: 'Ekle' }));
    await user.click(domains.getByRole('button', { name: 'Alan adlarını kaydet' }));
    await waitFor(() => expect(body).toEqual({ version: 7, domains: [{ domain: 'yeni.com', isDefault: true }], alternativesConfirmed: false, moveDefaults: false }));
  });

  it('removes a closed provider after naming the links that go with it', async () => {
    let removed = false;
    setup({
      [`GET ${API}/p-ldap/impact`]: { status: 200, body: { linkedUsers: 3, setPasswordLinks: 0 } },
      [`DELETE ${API}/p-ldap`]: () => {
        removed = true;
        return { status: 204 };
      },
    });
    const { user, router } = renderRoute(`${PATH}/p-ldap`);
    await user.click((await region('Durum')).getByRole('button', { name: 'Sağlayıcıyı kaldır' }));
    const dialog = within(await screen.findByRole('dialog'));
    expect(await dialog.findByText('Bu sağlayıcıya bağlı kullanıcı sayısı: 3')).toBeInTheDocument();
    await user.click(dialog.getByRole('button', { name: 'Kaldır' }));
    await waitFor(() => expect(removed).toBe(true));
    await waitFor(() => expect(router.state.location.pathname).toBe(PATH));
  });

  it('creates an OpenID Connect provider and opens it', async () => {
    let body: Record<string, unknown> = {};
    setup({
      [`POST ${API}/oidc`]: async (request) => {
        body = (await request.json()) as Record<string, unknown>;
        return { status: 201, body: { ...ENTRA_PROVIDER, id: 'p-new', displayName: 'Keycloak' } };
      },
    });
    const { user, router } = renderRoute(`${PATH}/new`);

    await chooseOption(user, 'Tür', 'OpenID Connect');
    await user.type(await screen.findByLabelText(/^Görünen ad/), 'Keycloak');
    await user.type(screen.getByLabelText(/^Sağlayıcı adresi/), 'https://sso.sirket.com/realms/it');
    await user.type(screen.getByLabelText(/^Uygulama \(Client\) ID/), 'proteosm');
    await user.type(screen.getByLabelText(/^İstemci sırrı/), 'deneme');
    await user.click(screen.getByRole('button', { name: 'Oluştur' }));

    await waitFor(() => expect(router.state.location.pathname).toBe(`${PATH}/p-new`));
    expect(body).toMatchObject({ displayName: 'Keycloak', scopes: ['openid', 'profile', 'email'], discoveryUrl: null, requireVerifiedEmail: true });
  });
});
