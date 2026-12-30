import { screen, waitFor, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { ENTRA_PROVIDER, LDAP_PROVIDER, LOCAL_PROVIDER } from '../../../test/authProviderData';
import { ADMIN_ME, EMPLOYEE_ME, mockApi, type MockRoutes } from '../../../test/mockApi';
import { renderRoute } from '../../../test/renderRoute';

const PATH = '/admin/identity-providers';
const API = '/api/v1/admin/auth-providers';

const setup = (extra: MockRoutes = {}) =>
  mockApi({
    'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME },
    [`GET ${API}`]: { status: 200, body: [LOCAL_PROVIDER, LDAP_PROVIDER, ENTRA_PROVIDER] },
    ...extra,
  });

const findRow = async (name: string) => {
  const cell = await screen.findByText(name);
  const row = cell.closest('tr');
  if (row === null) throw new Error(`No row for ${name}`);
  return within(row);
};

describe('IdentityProvidersPage', () => {
  it('lists type, domains and state of every provider', async () => {
    setup();
    renderRoute(PATH);

    const ldap = await findRow('Merkez dizini');
    expect(ldap.getByText('Active Directory (LDAP)')).toBeInTheDocument();
    expect(ldap.getByText('sirket.com')).toBeInTheDocument();
    expect(ldap.getByText('Kapalı')).toBeInTheDocument();
    expect((await findRow('Microsoft')).getByText('Test edilmedi')).toBeInTheDocument();
    expect((await findRow('Yerel')).getByText('Açık')).toBeInTheDocument();
  });

  it('says why the list could not be read', async () => {
    setup({ [`GET ${API}`]: { status: 403, body: { code: 'auth.forbidden' } } });
    renderRoute(PATH);
    expect(await screen.findByRole('alert')).toBeInTheDocument();
  });

  it('narrows the list by state', async () => {
    setup();
    renderRoute(`${PATH}?status=enabled`);
    await findRow('Yerel');
    expect(screen.queryByText('Merkez dizini')).not.toBeInTheDocument();
  });

  it('opens a provider only after a successful test', async () => {
    let body: unknown;
    setup({
      [`GET ${API}/p-ldap/impact`]: { status: 200, body: { linkedUsers: 0, setPasswordLinks: 0 } },
      [`POST ${API}/p-ldap/enable`]: async (request) => {
        body = await request.json();
        return { status: 200, body: { ...LDAP_PROVIDER, isEnabled: true } };
      },
    });
    const { user } = renderRoute(PATH);

    expect((await findRow('Microsoft')).getByRole('button', { name: 'Aç Microsoft' })).toHaveAttribute('aria-disabled', 'true');
    await user.click((await findRow('Merkez dizini')).getByRole('button', { name: 'Aç Merkez dizini' }));
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Onayla' }));
    await waitFor(() => expect(body).toEqual({ version: 7 }));
  });

  it('says that open sessions continue before a provider is closed', async () => {
    setup({
      [`GET ${API}`]: { status: 200, body: [LOCAL_PROVIDER, { ...LDAP_PROVIDER, isEnabled: true }] },
      [`GET ${API}/p-ldap/impact`]: { status: 200, body: { linkedUsers: 12, setPasswordLinks: 0 } },
    });
    const { user } = renderRoute(PATH);

    await user.click((await findRow('Merkez dizini')).getByRole('button', { name: 'Kapat Merkez dizini' }));
    const dialog = within(await screen.findByRole('dialog'));
    expect(dialog.getByText(/Açık oturumlar devam eder/)).toBeInTheDocument();
    expect(await dialog.findByText('Bu sağlayıcıya bağlı kullanıcı sayısı: 12')).toBeInTheDocument();
  });

  it('names how many people get a set-password email before local sign-in is opened', async () => {
    setup({
      [`GET ${API}`]: { status: 200, body: [{ ...LOCAL_PROVIDER, isEnabled: false }, { ...LDAP_PROVIDER, isEnabled: true }] },
      [`GET ${API}/p-local/impact`]: { status: 200, body: { linkedUsers: 0, setPasswordLinks: 4 } },
    });
    const { user } = renderRoute(PATH);

    await user.click((await findRow('Yerel')).getByRole('button', { name: 'Aç Yerel' }));
    expect(await within(await screen.findByRole('dialog')).findByText('Şifre belirleme e-postası gidecek kişi sayısı: 4')).toBeInTheDocument();
  });

  it('moves a provider up on the login page', async () => {
    let body: unknown;
    setup({
      [`PUT ${API}/order`]: async (request) => {
        body = await request.json();
        return { status: 200, body: [LDAP_PROVIDER, LOCAL_PROVIDER, ENTRA_PROVIDER] };
      },
    });
    const { user } = renderRoute(PATH);

    const ldap = await findRow('Merkez dizini');
    expect((await findRow('Yerel')).queryByRole('button', { name: /^Yukarı taşı/ })).not.toBeInTheDocument();
    await user.click(ldap.getByRole('button', { name: 'Yukarı taşı Merkez dizini' }));
    await waitFor(() => expect(body).toEqual({ ids: ['p-ldap', 'p-local', 'p-entra'] }));
  });

  it('warns an admin who has no local password', async () => {
    setup({ 'GET /api/v1/auth/me': { status: 200, body: { ...ADMIN_ME, hasLocalPassword: false } } });
    renderRoute(PATH);
    expect(await screen.findByText(/Hesabınızın yerel şifresi yok/)).toBeInTheDocument();
  });

  it('is in the admin menu', async () => {
    setup();
    renderRoute(PATH);
    expect(await screen.findByRole('link', { name: 'Kimlik sağlayıcıları' })).toHaveAttribute('href', PATH);
  });

  it('is closed to employees', async () => {
    setup({ 'GET /api/v1/auth/me': { status: 200, body: EMPLOYEE_ME } });
    const { router } = renderRoute(PATH);
    await waitFor(() => expect(router.state.location.pathname).not.toBe(PATH));
  });
});
