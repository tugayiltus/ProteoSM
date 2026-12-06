import { screen, within } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';

import { findAlert } from '../../../test/alerts';
import { ADMIN_ME, mockApi } from '../../../test/mockApi';
import { renderRoute } from '../../../test/renderRoute';

const pageOf = (items: unknown[]) => ({ items, page: 1, pageSize: 20, totalCount: items.length });
const TEAM = { id: 't-1', name: 'Saha Destek', isActive: true, memberCount: 1, version: 3 };
const MEMBER = { userId: 'm-1', firstName: 'Mert', lastName: 'Can', email: 'mert@example.com', role: 'it_staff', isActive: true };
const CANDIDATE = { id: 'm-2', firstName: 'Elif', lastName: 'Su', email: 'elif@example.com', role: 'it_staff', isActive: true, departmentId: null, departmentName: null, locationId: null, locationName: null, version: 1 };
const EMPLOYEE = { ...CANDIDATE, id: 'e-1', firstName: 'Çalışan', lastName: 'Kişi', email: 'calisan@example.com', role: 'employee' };

describe('TeamsPage', () => {
  it('lists members, offers only IT staff and admins, and shows server errors', async () => {
    mockApi({
      'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME },
      'GET /api/v1/admin/teams': { status: 200, body: pageOf([TEAM]) },
      'GET /api/v1/admin/teams/t-1': { status: 200, body: { id: 't-1', name: 'Saha Destek', isActive: true, version: 3, members: [MEMBER] } },
      'GET /api/v1/admin/users': { status: 200, body: pageOf([CANDIDATE, EMPLOYEE]) },
      'POST /api/v1/admin/teams/t-1/members': { status: 409, body: { code: 'teams.member_inactive' } },
    });
    const { user } = renderRoute('/admin/teams');

    await user.click((await screen.findAllByRole('button', { name: /^Üyeleri yönet/ }))[0]!);
    const dialog = await screen.findByRole('dialog');
    expect(await within(dialog).findByText('Mert Can')).toBeInTheDocument();
    await user.click(within(dialog).getByRole('combobox', { name: 'Eklenecek kişi' }));
    expect(screen.queryByRole('option', { name: /Çalışan Kişi/ })).not.toBeInTheDocument();
    await user.click(await screen.findByRole('option', { name: /Elif Su/ }));
    await user.click(within(dialog).getByRole('button', { name: 'Üye ekle' }));

    expect(await findAlert('Pasif kullanıcı ekibe eklenemez.')).toBeInTheDocument();
  });

  it('locks every remove button while one removal is running', async () => {
    const SECOND = { ...MEMBER, userId: 'm-3', firstName: 'Ali', lastName: 'Er', email: 'ali@example.com' };
    mockApi({
      'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME },
      'GET /api/v1/admin/teams': { status: 200, body: pageOf([TEAM]) },
      'GET /api/v1/admin/teams/t-1': { status: 200, body: { id: 't-1', name: 'Saha Destek', isActive: true, version: 3, members: [MEMBER, SECOND] } },
      'GET /api/v1/admin/users': { status: 200, body: pageOf([]) },
      'DELETE /api/v1/admin/teams/t-1/members/m-1': () => new Promise(() => undefined),
    });
    const { user } = renderRoute('/admin/teams');

    await user.click((await screen.findAllByRole('button', { name: /^Üyeleri yönet/ }))[0]!);
    const dialog = await screen.findByRole('dialog');
    await user.click(await within(dialog).findByRole('button', { name: 'Çıkar Mert Can' }));

    expect(within(dialog).getByRole('button', { name: 'Çıkar Ali Er' })).toHaveAttribute('aria-disabled', 'true');
  });

  it('shows the saved result after adding and removing a member', async () => {
    mockApi({
      'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME },
      'GET /api/v1/admin/teams': { status: 200, body: pageOf([TEAM]) },
      'GET /api/v1/admin/teams/t-1': { status: 200, body: { id: 't-1', name: 'Saha Destek', isActive: true, version: 3, members: [MEMBER] } },
      'GET /api/v1/admin/users': { status: 200, body: pageOf([CANDIDATE]) },
      'POST /api/v1/admin/teams/t-1/members': { status: 200, body: { id: 't-1', name: 'Saha Destek', isActive: true, version: 3, members: [MEMBER] } },
      'DELETE /api/v1/admin/teams/t-1/members/m-1': { status: 204 },
    });
    const { user } = renderRoute('/admin/teams');

    await user.click((await screen.findAllByRole('button', { name: /^Üyeleri yönet/ }))[0]!);
    const dialog = await screen.findByRole('dialog');
    expect(await within(dialog).findByText(/Yalnızca IT personeli ve yöneticiler ekibe eklenebilir/)).toBeInTheDocument();
    await user.click(within(dialog).getByRole('combobox', { name: 'Eklenecek kişi' }));
    await user.click(await screen.findByRole('option', { name: /Elif Su/ }));
    await user.click(within(dialog).getByRole('button', { name: 'Üye ekle' }));
    expect(await within(dialog).findByText(/Elif Su.*ekibe eklendi/)).toBeInTheDocument();

    await user.click(await within(dialog).findByRole('button', { name: 'Çıkar Mert Can' }));
    expect(await within(dialog).findByText('Mert Can ekipten çıkarıldı.')).toBeInTheDocument();
    expect(within(dialog).getByText(/hemen kaydedildi/)).toBeInTheDocument();
  });

  it('keeps the team escalation contact when only the name changes', async () => {
    const withContact = { ...TEAM, isDefaultIntake: false, escalationUserId: 'm-2', escalationUserName: 'Elif Su' };
    const api = mockApi({
      'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME },
      'GET /api/v1/admin/teams': { status: 200, body: pageOf([withContact]) },
      'GET /api/v1/admin/users': { status: 200, body: pageOf([CANDIDATE]) },
      'PUT /api/v1/admin/teams/t-1': { status: 200, body: { ...withContact, name: 'Saha', version: 4, members: [] } },
    });
    const { user } = renderRoute('/admin/teams');

    await user.click((await screen.findAllByRole('button', { name: /^Düzenle/ }))[0]!);
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Boşsa genel alıcı kullanılır.')).toBeInTheDocument();
    const name = within(dialog).getByRole('textbox', { name: /Ekip adı|Ad/ });
    await user.clear(name);
    await user.type(name, 'Saha');
    await user.click(within(dialog).getByRole('button', { name: 'Kaydet' }));

    await vi.waitFor(() => expect(api.calls.some((c) => c.method === 'PUT')).toBe(true));
    const body: unknown = await api.calls.find((c) => c.method === 'PUT')?.clone().json();
    expect(body).toEqual({ version: 3, name: 'Saha', isDefaultIntake: false, escalationUserId: 'm-2' });
  });

  it('keeps the intake flag on until another team takes it', async () => {
    const intake = { ...TEAM, isDefaultIntake: true, escalationUserId: null, escalationUserName: null };
    mockApi({
      'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME },
      'GET /api/v1/admin/teams': { status: 200, body: pageOf([intake]) },
      'GET /api/v1/admin/users': { status: 200, body: pageOf([CANDIDATE]) },
    });
    const { user } = renderRoute('/admin/teams');

    await user.click((await screen.findAllByRole('button', { name: /^Düzenle/ }))[0]!);
    const dialog = await screen.findByRole('dialog');

    expect(within(dialog).getByRole('switch', { name: /Yeni kayıtları bu ekip alsın/ })).toHaveAttribute('aria-disabled', 'true');
    expect(within(dialog).getByText(/Değiştirmek için başka bir ekipte/)).toBeInTheDocument();
  });
});
