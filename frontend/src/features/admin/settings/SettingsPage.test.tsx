import { act, screen, waitFor, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { ADMIN_ME, mockApi } from '../../../test/mockApi';
import { renderRoute } from '../../../test/renderRoute';

// A static page with no data or lazy chunk: nothing renders after the test environment closes.
const STATIC_PAGE = '/no-such-page';
const PATH = '/api/v1/admin/system-settings';
const SETTINGS = { licenceNoticeDays: 30, warrantyWindowDays: 90, version: 7 };

describe('SettingsPage', () => {
  it('saves the values with the version they were read with', async () => {
    const api = mockApi({
      'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME },
      [`GET ${PATH}`]: { status: 200, body: SETTINGS },
      [`PUT ${PATH}`]: { status: 200, body: { ...SETTINGS, licenceNoticeDays: 45, version: 8 } },
    });
    const { user } = renderRoute('/admin/settings');
    const notice = await screen.findByLabelText(/Lisans bitiş uyarısı/);
    await user.clear(notice);
    await user.type(notice, '45');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    expect(await screen.findByText('Ayarlar kaydedildi.')).toBeInTheDocument();
    const body: unknown = await api.calls.find((c) => c.method === 'PUT')?.clone().json();
    expect(body).toEqual({ licenceNoticeDays: 45, warrantyWindowDays: 90, escalationUserId: null, version: 7 });
  });

  it('shows the saved values from the server after a save', async () => {
    mockApi({
      'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME },
      [`GET ${PATH}`]: { status: 200, body: SETTINGS },
      [`PUT ${PATH}`]: { status: 200, body: { ...SETTINGS, licenceNoticeDays: 46, version: 8 } },
    });
    const { user } = renderRoute('/admin/settings');
    const notice = await screen.findByLabelText(/Lisans bitiş uyarısı/);
    await user.clear(notice);
    await user.type(notice, '45');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(screen.getByLabelText(/Lisans bitiş uyarısı/)).toHaveValue('46'));
  });

  it('refuses a value out of range before it reaches the server', async () => {
    const api = mockApi({ 'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME }, [`GET ${PATH}`]: { status: 200, body: SETTINGS } });
    const { user } = renderRoute('/admin/settings');
    const notice = await screen.findByLabelText(/Lisans bitiş uyarısı/);
    await user.clear(notice);
    await user.type(notice, '400');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    expect(await screen.findByText('Geçersiz değer.')).toBeInTheDocument();
    expect(api.calls.some((c) => c.method === 'PUT')).toBe(false);
  });

  it('keeps the input and the warning after a conflict, and saves over the reloaded version', async () => {
    let current = SETTINGS;
    const api = mockApi({ 'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME }, [`PUT ${PATH}`]: { status: 409, body: { code: 'concurrency.conflict' } } });
    api.set(`GET ${PATH}`, () => ({ status: 200, body: current }));
    const { user } = renderRoute('/admin/settings');
    const notice = await screen.findByLabelText(/Lisans bitiş uyarısı/);
    await user.clear(notice);
    await user.type(notice, '45');
    current = { ...SETTINGS, warrantyWindowDays: 60, version: 9 };
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(api.calls.filter((c) => c.method === 'GET' && c.url.includes(PATH)).length).toBeGreaterThan(1));
    expect(await screen.findByText(/başka biri tarafından değiştirildi/)).toBeInTheDocument();
    expect(screen.getByLabelText(/Lisans bitiş uyarısı/)).toHaveValue('45');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(api.calls.filter((c) => c.method === 'PUT')).toHaveLength(2));
    const body: unknown = await api.calls.filter((c) => c.method === 'PUT').at(-1)?.clone().json();
    expect(body).toEqual({ licenceNoticeDays: 45, warrantyWindowDays: 60, escalationUserId: null, version: 9 });
  });

  it('names the flow each setting changes', async () => {
    mockApi({ 'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME }, [`GET ${PATH}`]: { status: 200, body: SETTINGS } });
    renderRoute('/admin/settings');

    expect(await screen.findByText(/Etkilediği akış: Lisans bitiş uyarısı e-postaları ve Lisanslar ekranı\./)).toBeInTheDocument();
    expect(screen.getByText(/Etkilediği akış: Garanti raporu \(Raporlar\)\./)).toBeInTheDocument();
  });

  it('keeps a saved escalation contact that is no longer active and sends a new choice', async () => {
    const lead = { id: 'u-2', firstName: 'Elif', lastName: 'Su', email: 'elif@example.com', role: 'it_staff', isActive: true };
    const api = mockApi({
      'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME },
      [`GET ${PATH}`]: { status: 200, body: { ...SETTINGS, escalationUserId: 'u-gone', escalationUserName: 'Eski Lider' } },
      'GET /api/v1/admin/users': { status: 200, body: { items: [lead], page: 1, pageSize: 20, totalCount: 1 } },
      [`PUT ${PATH}`]: { status: 200, body: { ...SETTINGS, escalationUserId: 'u-2', escalationUserName: 'Elif Su', version: 8 } },
    });
    const { user } = renderRoute('/admin/settings');

    const picker = await screen.findByRole('combobox', { name: /SLA eskalasyon alıcısı/ });
    expect((await screen.findAllByText('Eski Lider (pasif)')).length).toBeGreaterThan(0);
    await user.click(picker);
    await user.click(await screen.findByRole('option', { name: /Elif Su/ }));
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => expect(api.calls.some((c) => c.method === 'PUT')).toBe(true));
    const body: unknown = await api.calls.find((c) => c.method === 'PUT')?.clone().json();
    expect(body).toEqual({ licenceNoticeDays: 30, warrantyWindowDays: 90, escalationUserId: 'u-2', version: 7 });
  });

  it('asks before leaving with unsaved values and not after the save', async () => {
    mockApi({
      'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME },
      [`GET ${PATH}`]: { status: 200, body: SETTINGS },
      [`PUT ${PATH}`]: { status: 200, body: { ...SETTINGS, licenceNoticeDays: 45, version: 8 } },
    });
    const { router, user } = renderRoute('/admin/settings');

    const notice = await screen.findByLabelText(/Lisans bitiş uyarısı/);
    await user.clear(notice);
    await user.type(notice, '45');
    // The number field commits its draft on blur, as a click on a link does.
    await user.tab();
    await act(() => router.navigate(STATIC_PAGE));
    const dialog = await screen.findByRole('dialog', { name: 'Kaydedilmemiş değişiklikler' });
    await user.click(within(dialog).getByRole('button', { name: 'Vazgeç' }));
    expect(router.state.location.pathname).toBe('/admin/settings');

    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    expect((await screen.findAllByText('Ayarlar kaydedildi.')).length).toBeGreaterThan(0);
    await act(() => router.navigate(STATIC_PAGE));
    expect(router.state.location.pathname).toBe(STATIC_PAGE);
    expect(await screen.findByRole('heading', { level: 1, name: 'Sayfa bulunamadı' })).toBeInTheDocument();
  });
});
