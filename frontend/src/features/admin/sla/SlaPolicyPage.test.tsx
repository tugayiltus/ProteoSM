import { act, screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { ADMIN_ME, mockApi } from '../../../test/mockApi';
import { renderRoute } from '../../../test/renderRoute';
import { chooseOption } from '../../../test/select';

const MINUTES: Record<string, [number, number]> = { p1: [30, 240], p2: [60, 480], p3: [240, 1620], p4: [480, 2700] };
const OVERRIDE = { kind: 'request', priority: 'p3', requestTypeId: 'rt-1', metric: 'resolution', targetMinutes: 100, warningPercent: 50, alwaysOpen: false };
// A static page with no data or lazy chunk: nothing renders after the test environment closes.
const STATIC_PAGE = '/no-such-page';
const SAP_ID = '0198c1d2-0000-7000-8000-000000000001';
const MAIL_ID = '0198c1d2-0000-7000-8000-000000000002';
const SERVICE_ROW = { kind: 'incident', priority: 'p1', requestTypeId: null, serviceId: SAP_ID, alwaysOpen: true, warningPercent: 75 };
const SERVICE_TARGETS = [
  { ...SERVICE_ROW, metric: 'first_response', targetMinutes: 15 },
  { ...SERVICE_ROW, metric: 'resolution', targetMinutes: 120 },
];
const SERVICES = {
  items: [
    { id: SAP_ID, name: 'SAP Finans', ownerTeamId: 't-1', ownerTeamName: 'Saha Destek', isActive: true, assetCount: 0, openTicketCount: 0 },
    { id: MAIL_ID, name: 'E-posta', ownerTeamId: 't-1', ownerTeamName: 'Saha Destek', isActive: true, assetCount: 0, openTicketCount: 0 },
  ],
  total: 2,
  page: 1,
  pageSize: 200,
};

function targets() {
  return ['incident', 'request'].flatMap((kind) =>
    Object.entries(MINUTES).flatMap(([priority, [first, resolution]]) => [
      { kind, priority, requestTypeId: null, metric: 'first_response', targetMinutes: first, warningPercent: 75, alwaysOpen: false },
      { kind, priority, requestTypeId: null, metric: 'resolution', targetMinutes: resolution, warningPercent: 75, alwaysOpen: false },
    ]),
  );
}

const policy = (number: number, extra: unknown[] = []) => ({
  versionId: `v-${number}`,
  number,
  createdAt: '2026-09-27T09:00:00Z',
  createdBy: 'u-1',
  targets: [...targets(), ...extra],
  pauseRules: [
    { holdReason: 'user', pausesFirstResponse: false, pausesResolution: true },
    { holdReason: 'manager_approval', pausesFirstResponse: false, pausesResolution: true },
  ],
});

describe('SlaPolicyPage', () => {
  it('shows the current version with its targets and pause rules', async () => {
    mockApi({ 'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME }, 'GET /api/v1/admin/sla/policy': { status: 200, body: policy(1) } });
    renderRoute('/admin/sla/policy');

    expect(await screen.findByText('Geçerli sürüm: 1')).toBeInTheDocument();
    expect(screen.getByLabelText('Arıza P1 · Kritik İlk yanıt Hedef (dk)')).toHaveValue('30');
    expect(screen.getByRole('checkbox', { name: 'Kullanıcıdan yanıt bekleniyor: Çözüm durur' })).toBeChecked();
    expect(screen.getByRole('checkbox', { name: 'Kullanıcıdan yanıt bekleniyor: İlk yanıt durur' })).not.toBeChecked();
  });

  it('saves a new version, keeps request-type overrides and shows the new version', async () => {
    let posted: { targets: unknown[]; pauseRules: unknown[] } | undefined;
    mockApi({
      'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME },
      'GET /api/v1/admin/sla/policy': { status: 200, body: policy(1, [OVERRIDE]) },
      'POST /api/v1/admin/sla/policy': async (request) => {
        posted = (await request.json()) as { targets: unknown[]; pauseRules: unknown[] };
        return { status: 201, body: policy(2, [OVERRIDE]) };
      },
    });
    const { user } = renderRoute('/admin/sla/policy');

    const field = await screen.findByLabelText('Arıza P1 · Kritik İlk yanıt Hedef (dk)');
    await user.clear(field);
    await user.type(field, '45');
    await user.click(screen.getByRole('button', { name: 'Yeni sürüm olarak kaydet' }));

    expect(await screen.findByText('Geçerli sürüm: 2')).toBeInTheDocument();
    expect((await screen.findAllByText('Yeni sürüm oluşturuldu.')).length).toBeGreaterThan(0);
    expect(posted?.targets).toHaveLength(17);
    expect(posted?.targets).toContainEqual({ kind: 'incident', priority: 'p1', requestTypeId: null, metric: 'first_response', targetMinutes: 45, warningPercent: 75, alwaysOpen: false });
    expect(posted?.targets).toContainEqual(OVERRIDE);
    expect(posted?.pauseRules).toHaveLength(2);
  });

  it('keeps service targets, adds a new one with the base warning percent and lists the change', async () => {
    let posted: { targets: unknown[] } | undefined;
    mockApi({
      'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME },
      'GET /api/v1/services': { status: 200, body: SERVICES },
      'GET /api/v1/admin/sla/policy': { status: 200, body: policy(1, SERVICE_TARGETS) },
      'POST /api/v1/admin/sla/policy': async (request) => {
        posted = (await request.json()) as { targets: unknown[] };
        return { status: 201, body: policy(2, SERVICE_TARGETS) };
      },
    });
    const { user } = renderRoute('/admin/sla/policy');

    expect(await screen.findByText('Hedeflerde ve duraklatma kurallarında değişiklik yok.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Hedef ekle' }));
    expect(await screen.findByText('Hizmete özel hedefler değişiyor.')).toBeInTheDocument();

    const rows = screen.getAllByRole('row').slice(-1);
    const row = rows[0];
    if (row === undefined) {
      throw new Error('new service row missing');
    }
    await chooseOption(user, 'Hizmet', 'E-posta', row);
    const first = within(row).getByLabelText('İlk yanıt Hedef (dk)');
    const resolution = within(row).getByLabelText('Çözüm Hedef (dk)');
    await user.type(first, '20');
    await user.type(resolution, '240');
    await user.click(screen.getByRole('button', { name: 'Yeni sürüm olarak kaydet' }));

    expect(await screen.findByText('Geçerli sürüm: 2')).toBeInTheDocument();
    expect(posted?.targets).toHaveLength(20);
    for (const target of SERVICE_TARGETS) {
      expect(posted?.targets).toContainEqual(target);
    }
    expect(posted?.targets).toContainEqual({ kind: 'incident', priority: 'p2', requestTypeId: null, serviceId: MAIL_ID, metric: 'resolution', targetMinutes: 240, warningPercent: 75, alwaysOpen: true });
  });

  it('refuses a service row without a service', async () => {
    const api = mockApi({ 'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME }, 'GET /api/v1/admin/sla/policy': { status: 200, body: policy(1) } });
    const { user } = renderRoute('/admin/sla/policy');

    await user.click(await screen.findByRole('button', { name: 'Hedef ekle' }));
    await user.click(screen.getByRole('button', { name: 'Yeni sürüm olarak kaydet' }));

    expect(await screen.findByText(/Hedefler 1 veya daha büyük/)).toBeInTheDocument();
    expect(api.calls.some((c) => c.method === 'POST')).toBe(false);
  });

  it('refuses an empty target without calling the API', async () => {
    const api = mockApi({ 'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME }, 'GET /api/v1/admin/sla/policy': { status: 200, body: policy(1) } });
    const { user } = renderRoute('/admin/sla/policy');

    await user.clear(await screen.findByLabelText('Arıza P1 · Kritik İlk yanıt Hedef (dk)'));
    await user.click(screen.getByRole('button', { name: 'Yeni sürüm olarak kaydet' }));

    expect(await screen.findByText(/Hedefler 1 veya daha büyük/)).toBeInTheDocument();
    expect(api.calls.some((c) => c.method === 'POST')).toBe(false);
  });

  it('saves_problem_targets_with_version', async () => {
    const PROBLEM_TARGETS = {
      version: 42,
      targets: [
        { impact: 'high', targetMinutes: 960, warningPercent: 80 },
        { impact: 'medium', targetMinutes: 2400, warningPercent: 80 },
        { impact: 'low', targetMinutes: 4800, warningPercent: 80 },
      ],
    };
    let put: { targets: unknown[]; version: number } | undefined;
    mockApi({
      'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME },
      'GET /api/v1/admin/sla/policy': { status: 200, body: policy(1) },
      'GET /api/v1/admin/sla/problem-targets': { status: 200, body: PROBLEM_TARGETS },
      'PUT /api/v1/admin/sla/problem-targets': async (request) => {
        put = (await request.json()) as { targets: unknown[]; version: number };
        return { status: 200, body: { ...PROBLEM_TARGETS, version: 43 } };
      },
    });
    const { user } = renderRoute('/admin/sla/policy');
    const field = await screen.findByLabelText('Yüksek Hedef (dk)');
    expect(field).toHaveValue('960');
    await user.clear(field);
    await user.type(field, '600');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    expect((await screen.findAllByText('Problem hedefleri kaydedildi.')).length).toBeGreaterThan(0);
    expect(put?.version).toBe(42);
    expect(put?.targets).toContainEqual({ impact: 'high', targetMinutes: 600, warningPercent: 80 });
    expect(put?.targets).toHaveLength(3);
  });

  it('shows an error state when problem targets fail to load', async () => {
    mockApi({
      'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME },
      'GET /api/v1/admin/sla/policy': { status: 200, body: policy(1) },
      'GET /api/v1/admin/sla/problem-targets': { status: 500, body: { code: 'server.error' } },
    });
    renderRoute('/admin/sla/policy');
    expect(await screen.findByRole('button', { name: /Yeniden dene/ })).toBeInTheDocument();
  });

  it('shows hours and minutes beside a business-minute target', async () => {
    mockApi({ 'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME }, 'GET /api/v1/admin/sla/policy': { status: 200, body: policy(1) } });
    const { user } = renderRoute('/admin/sla/policy');

    const field = await screen.findByLabelText('Arıza P1 · Kritik İlk yanıt Hedef (dk)');
    await user.clear(field);
    await user.type(field, '150');

    await user.tab();

    expect(await screen.findByText('2 sa 30 dk iş süresi')).toBeInTheDocument();
  });

  it('lists changed targets old to new and says only later tickets get the new version', async () => {
    mockApi({ 'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME }, 'GET /api/v1/admin/sla/policy': { status: 200, body: policy(1) } });
    const { user } = renderRoute('/admin/sla/policy');

    expect(await screen.findByText('Hedeflerde ve duraklatma kurallarında değişiklik yok.')).toBeInTheDocument();
    expect(screen.getByText('Yeni sürüm yalnızca bundan sonra açılan kayıtlara uygulanır.')).toBeInTheDocument();
    const field = screen.getByLabelText('Arıza P1 · Kritik İlk yanıt Hedef (dk)');
    await user.clear(field);
    await user.type(field, '90');
    await user.click(screen.getByRole('checkbox', { name: 'Kullanıcıdan yanıt bekleniyor: İlk yanıt durur' }));

    expect(await screen.findByText('Hedef: 30 dk → 90 dk (1 sa 30 dk)')).toBeInTheDocument();
    expect(screen.getByText('Duraklatma kuralı değişiyor.')).toBeInTheDocument();
    expect(screen.queryByText('Hedeflerde ve duraklatma kurallarında değişiklik yok.')).not.toBeInTheDocument();
  });

  it('asks before leaving with unsaved targets and not after the save', async () => {
    mockApi({
      'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME },
      'GET /api/v1/admin/sla/policy': { status: 200, body: policy(1) },
      'POST /api/v1/admin/sla/policy': { status: 201, body: policy(2) },
    });
    const { router, user } = renderRoute('/admin/sla/policy');

    const field = await screen.findByLabelText('Arıza P1 · Kritik İlk yanıt Hedef (dk)');
    await user.clear(field);
    await user.type(field, '45');
    // The number field commits its draft on blur, as a click on a link does.
    await user.tab();
    await act(() => router.navigate(STATIC_PAGE));
    const dialog = await screen.findByRole('dialog', { name: 'Kaydedilmemiş değişiklikler' });
    await user.click(within(dialog).getByRole('button', { name: 'Vazgeç' }));
    expect(router.state.location.pathname).toBe('/admin/sla/policy');

    await user.click(screen.getByRole('button', { name: 'Yeni sürüm olarak kaydet' }));
    expect(await screen.findByText('Geçerli sürüm: 2')).toBeInTheDocument();
    await act(() => router.navigate(STATIC_PAGE));
    expect(router.state.location.pathname).toBe(STATIC_PAGE);
    expect(await screen.findByRole('heading', { level: 1, name: 'Sayfa bulunamadı' })).toBeInTheDocument();
  });
});
