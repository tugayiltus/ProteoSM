import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { ADMIN_ME, EMPLOYEE_ME, IT_ME, mockApi } from '../../test/mockApi';
import { renderRoute } from '../../test/renderRoute';
import { CHANGE_REPORT, INCIDENTS, PROBLEM_REPORT, RATING_AVERAGE, REFERENCE_ROUTES, reportResult, SLA_COMPLIANCE, TASK_REPORT, TEAM_ID, TEAM_LOAD, VOLUME } from '../../test/reportData';
import { chooseOption } from '../../test/select';

/** An explicit range, so the default last-30-days period does not apply. */
const RANGE = 'from=2026-09-01&to=2026-09-30';

const reportCalls = (api: ReturnType<typeof mockApi>, report: string) =>
  api.calls.filter((c) => c.method === 'GET' && new URL(c.url).pathname === `/api/v1/reports/${report}`);

const routes = (me: object = ADMIN_ME) => ({
  'GET /api/v1/auth/me': { status: 200, body: me },
  'GET /api/v1/reports/incidents': { status: 200, body: INCIDENTS },
  'GET /api/v1/reports/operations': { status: 200, body: reportResult('operations', [TEAM_LOAD], 'teams') },
  'GET /api/v1/reports/assets': { status: 200, body: reportResult('assets', []) },
  'GET /api/v1/reports/changes': { status: 200, body: CHANGE_REPORT },
  'GET /api/v1/reports/tasks': { status: 200, body: TASK_REPORT },
  'GET /api/v1/reports/problems': { status: 200, body: PROBLEM_REPORT },
  ...REFERENCE_ROUTES,
});

describe('ReportsPage', () => {
  it('opens the incident report from /reports and shows its tabs and figures', async () => {
    mockApi(routes());
    const { router } = renderRoute('/reports');

    expect(await screen.findByRole('link', { name: 'Açılan kayıt' })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe('/reports/incidents');
    const tabs = screen.getByRole('navigation', { name: 'Rapor türleri' });
    const names = ['Olaylar', 'Talepler', 'Operasyon', 'Transferler', 'Envanter', 'Garanti', 'Değişiklikler', 'Görevler', 'Problemler', 'Lisanslar'];
    expect(within(tabs).getAllByRole('link')).toHaveLength(names.length);
    for (const name of names) {
      expect(within(tabs).getByRole('link', { name })).toBeInTheDocument();
    }
    expect(within(tabs).getByRole('link', { name: 'Olaylar' })).toHaveAttribute('aria-current');
    expect(within(tabs).getByRole('link', { name: 'Talepler' })).not.toHaveAttribute('aria-current');
    expect(screen.getByText('Kapsam: tüm kayıtlar')).toBeInTheDocument();
    // The sidebar has the same link; this one is the page's own.
    expect(within(screen.getByRole('main')).getByRole('link', { name: 'Dışa aktarımlarım' })).toHaveAttribute('href', '/reports/exports');
  });

  it('names each figure card by its title and describes it by its headline value', async () => {
    mockApi(routes());
    renderRoute('/reports/incidents');

    const card = await screen.findByRole('article', { name: 'Açılan kayıt' });
    expect(card).toHaveAccessibleDescription(String(VOLUME.value));
  });

  it('names the period on a figure without data and shows the ratio parts', async () => {
    mockApi(routes());
    renderRoute('/reports/incidents');

    const card = await screen.findByRole('article', { name: 'Kayıt olmayan göstergeler' });
    expect(within(card).getByText('Son 30 gün için kayıt yok.')).toBeInTheDocument();
    expect(within(card).getByText('İlk yanıt süresi')).toBeInTheDocument();
    expect(screen.queryByRole('article', { name: 'İlk yanıt süresi' })).not.toBeInTheDocument();
    const ratio = screen.getByRole('link', { name: 'SLA uyumu' }).closest('article') as HTMLElement;
    expect(within(ratio).getByText('%75')).toBeInTheDocument();
    expect(within(ratio).getByText('3 / 4')).toBeInTheDocument();
  });

  it('shows the average rating with one decimal over the highest score', async () => {
    mockApi({ ...routes(), 'GET /api/v1/reports/incidents': { status: 200, body: reportResult('incidents', [RATING_AVERAGE]) } });
    renderRoute('/reports/incidents');

    const card = await screen.findByRole('article', { name: 'Ortalama memnuniyet puanı' });
    expect(within(card).getByText('3,7 / 5')).toBeInTheDocument();
    expect(within(card).getByText('11 / 3')).toBeInTheDocument();
  });

  it('writes the filter bar to the URL and restores it on reload', async () => {
    const api = mockApi(routes());
    const { user, router } = renderRoute(`/reports/incidents?${RANGE}`);

    await chooseOption(user, 'Öncelik', 'P1 · Kritik');
    await chooseOption(user, 'Durum', 'Açık');

    expect(new URLSearchParams(router.state.location.search).get('priority')).toBe('p1');
    await waitFor(() => expect(reportCalls(api, 'incidents').some((c) => new URL(c.url).search === `?${RANGE}&priority=p1&status=open`)).toBe(true));

    await router.navigate('/reports/incidents?priority=p1&status=open&teamId=bad');
    expect(await screen.findByRole('combobox', { name: 'Öncelik' })).toHaveTextContent('P1 · Kritik');
    expect(screen.getByRole('combobox', { name: 'Durum' })).toHaveTextContent('Açık');
    expect(screen.getByRole('combobox', { name: 'Ekip' })).toHaveTextContent('Tümü');

    await user.click(screen.getByRole('button', { name: 'Temizle' }));
    expect(router.state.location.search).toBe('');
  });

  it('keeps a half-typed day in the field and writes only a valid day to the URL', async () => {
    mockApi(routes());
    const { router } = renderRoute('/reports/incidents?priority=p1');
    const from = await screen.findByLabelText('Başlangıç tarihi');
    const fromParam = () => new URLSearchParams(router.state.location.search).get('from');

    fireEvent.change(from, { target: { value: '0002-05-10' } });
    expect(from).toHaveValue('0002-05-10');
    expect(fromParam()).toBeNull();

    fireEvent.change(from, { target: { value: '2026-05-10' } });
    await waitFor(() => expect(fromParam()).toBe('2026-05-10'));
    expect(from).toHaveValue('2026-05-10');

    fireEvent.change(from, { target: { value: '0020-05-10' } });
    expect(from).toHaveValue('0020-05-10');
    expect(fromParam()).toBe('2026-05-10');

    fireEvent.click(screen.getByRole('button', { name: 'Temizle' }));
    await waitFor(() => expect(router.state.location.search).toBe(''));
    // Cleared filters fall back to the default period, not to an empty day.
    expect(from).not.toHaveValue('2026-05-10');
  });

  it('groups figures without data in one card that names the period and links to no empty list', async () => {
    const empty = { ...INCIDENTS, figures: [{ ...SLA_COMPLIANCE, value: null, numerator: 0, denominator: 0 }] };
    mockApi({ ...routes(), 'GET /api/v1/reports/incidents': { status: 200, body: empty } });
    renderRoute(`/reports/incidents?${RANGE}`);

    const card = await screen.findByRole('article', { name: 'Kayıt olmayan göstergeler' });
    expect(within(card).getByText('1 Eyl 2026 – 30 Eyl 2026 için kayıt yok.')).toBeInTheDocument();
    expect(within(card).getByText('SLA uyumu')).toBeInTheDocument();
    expect(within(card).queryByRole('link')).not.toBeInTheDocument();
  });

  it('builds the drill-down URL of a card with the same filters', async () => {
    mockApi(routes());
    const { user, router } = renderRoute(`/reports/incidents?${RANGE}&priority=p1`);

    await user.click(await screen.findByRole('link', { name: 'Açılan kayıt' }));

    await waitFor(() => expect(router.state.location.pathname).toBe('/reports/incidents/list'));
    expect(router.state.location.search).toBe(`?metric=volume&${RANGE}&priority=p1`);
  });

  it('links each bucket and a ratio denominator to its own drill-down', async () => {
    mockApi(routes());
    renderRoute(`/reports/incidents?${RANGE}&priority=p1`);

    expect(await screen.findByRole('link', { name: '8 gün ve üzeri' })).toHaveAttribute('href', `/reports/incidents/list?metric=open_backlog&bucket=8%2B&${RANGE}&priority=p1`);
    expect(screen.getByRole('link', { name: 'Tümünü listele (4)' })).toHaveAttribute('href', `/reports/incidents/list?metric=sla_compliance&part=denominator&${RANGE}&priority=p1`);
    expect(await screen.findAllByTestId('distribution-chart')).not.toHaveLength(0);
  });

  it('shows the five change figures with only the period and team filters', async () => {
    const api = mockApi(routes());
    renderRoute(`/reports/changes?priority=p1&teamId=${TEAM_ID}`);

    for (const title of ['Sonuca göre kapanan değişiklikler', 'Başarı oranı', 'Riske göre', 'İptal edilen değişiklikler', 'Sorun çıkaran değişiklikler']) {
      expect(await screen.findByRole('article', { name: title })).toBeInTheDocument();
    }
    const success = screen.getByRole('article', { name: 'Başarı oranı' });
    expect(within(success).getByText('%75')).toBeInTheDocument();
    expect(screen.getByRole('combobox', { name: 'Ekip' })).toBeInTheDocument();
    expect(screen.queryByRole('combobox', { name: 'Öncelik' })).not.toBeInTheDocument();
    expect(screen.queryByRole('combobox', { name: 'Durum' })).not.toBeInTheDocument();
    const query = new URL(reportCalls(api, 'changes')[0]?.url ?? '').searchParams;
    expect(query.get('priority')).toBeNull();
    expect(query.get('from')).not.toBeNull();
  });

  it('shows the four task figures, with the median beside the average completion time', async () => {
    mockApi(routes());
    renderRoute('/reports/tasks');

    for (const title of ['Gecikmiş görevler', 'Duruma göre', 'Tamamlanma süresi', 'Ekibe göre']) {
      expect(await screen.findByRole('article', { name: title })).toBeInTheDocument();
    }
    const completion = screen.getByRole('article', { name: 'Tamamlanma süresi' });
    expect(within(completion).getByText('Ortanca')).toBeInTheDocument();
    expect(within(completion).getByText('2 sa 0 dk')).toBeInTheDocument();
  });

  it('shows the five problem figures over a period, with the impact and incident-count buckets', async () => {
    const api = mockApi(routes());
    renderRoute('/reports/problems');

    for (const title of ['Açık bilinen hatalar', 'Çözülen problemler', 'Çözüm süresi', 'Etkiye göre problemler', 'Problem başına arıza']) {
      expect(await screen.findByRole('article', { name: title })).toBeInTheDocument();
    }
    const perProblem = screen.getByRole('article', { name: 'Problem başına arıza' });
    for (const bucket of ['1 arıza', '2–5 arıza', '6 ve üzeri arıza']) {
      expect(within(perProblem).getByText(bucket)).toBeInTheDocument();
    }
    expect(within(screen.getByRole('article', { name: 'Etkiye göre problemler' })).getByText('Yüksek')).toBeInTheDocument();
    expect(screen.getByRole('combobox', { name: 'Ekip' })).toBeInTheDocument();
    expect(new URL(reportCalls(api, 'problems')[0]?.url ?? '').searchParams.get('from')).not.toBeNull();
  });

  it('drops filters the change and task tabs do not use', async () => {
    mockApi(routes());
    renderRoute(`/reports/incidents?priority=p1&teamId=${TEAM_ID}`);

    const tabs = await screen.findByRole('navigation', { name: 'Rapor türleri' });
    expect(within(tabs).getByRole('link', { name: 'Değişiklikler' })).toHaveAttribute('href', `/reports/changes?teamId=${TEAM_ID}`);
    expect(within(tabs).getByRole('link', { name: 'Görevler' })).toHaveAttribute('href', `/reports/tasks?teamId=${TEAM_ID}`);
  });

  it('keeps only the filters the next tab understands', async () => {
    mockApi(routes());
    renderRoute('/reports/incidents?priority=p1&status=open');

    const tabs = await screen.findByRole('navigation', { name: 'Rapor türleri' });
    expect(within(tabs).getByRole('link', { name: 'Operasyon' })).toHaveAttribute('href', '/reports/operations?priority=p1&status=open');
    expect(within(tabs).getByRole('link', { name: 'Envanter' })).toHaveAttribute('href', '/reports/assets');
  });

  it('labels the team scope of IT staff and shows bucket names from the server', async () => {
    mockApi(routes(IT_ME));
    renderRoute('/reports/operations');

    expect(await screen.findByText('Kapsam: yalnızca ekiplerinizin kayıtları')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Ağ Ekibi' })).toBeInTheDocument();
  });

  it('shows an empty message when a report has no figures', async () => {
    mockApi(routes());
    renderRoute('/reports/assets');

    expect(await screen.findByText('Bu rapor için gösterilecek sonuç yok.')).toBeInTheDocument();
  });

  it('says so for an unknown report', async () => {
    mockApi(routes());
    renderRoute('/reports/payroll');

    expect(await screen.findByText('Böyle bir rapor yok.')).toBeInTheDocument();
  });

  it('shows the 403 page to an employee on a direct URL', async () => {
    const api = mockApi(routes(EMPLOYEE_ME));
    renderRoute('/reports/incidents');

    expect(await screen.findByRole('heading', { name: 'Bu sayfayı görme yetkiniz yok' })).toBeInTheDocument();
    expect(reportCalls(api, 'incidents')).toHaveLength(0);
  });

  it('shows the server error', async () => {
    mockApi({ ...routes(), 'GET /api/v1/reports/incidents': { status: 400, body: { code: 'reports.invalid_filter' } } });
    renderRoute('/reports/incidents');

    expect(await screen.findByText(/Rapor filtresi geçersiz/)).toBeInTheDocument();
  });

  it('shows the by-service figure with the Hizmet yok bucket', async () => {
    const withService = { ...PROBLEM_REPORT, figures: [...PROBLEM_REPORT.figures, { ...PROBLEM_REPORT.figures[0], metric: 'by_service', shape: 'distribution', value: 3, buckets: [{ key: 'svc-1', label: 'SAP', count: 2 }, { key: 'none', label: null, count: 1 }] }] };
    mockApi({ ...routes(), 'GET /api/v1/reports/problems': { status: 200, body: withService } } as never);
    renderRoute('/reports/problems');

    const figure = await screen.findByRole('article', { name: 'Hizmete göre' });
    expect(within(figure).getByText('SAP')).toBeInTheDocument();
    expect(within(figure).getByText('Hizmet yok')).toBeInTheDocument();
    expect(within(figure).queryByRole('link')).not.toBeInTheDocument();
  });
  it('lists the filters that apply to the open tab and keeps only shared ones when the tab changes', async () => {
    mockApi(routes());
    const { user, router } = renderRoute(`/reports/incidents?${RANGE}&priority=p1&teamId=${TEAM_ID}`);
    expect(await screen.findByText(/Bu sekmede geçerli filtreler: .*Öncelik.*Ekip/)).toBeInTheDocument();

    await user.click(within(screen.getByRole('navigation', { name: 'Rapor türleri' })).getByRole('link', { name: 'Görevler' }));
    await waitFor(() => expect(router.state.location.pathname).toBe('/reports/tasks'));
    expect(await screen.findByText(/Bu sekmede geçerli filtreler: Başlangıç tarihi, Bitiş tarihi, Ekip\./)).toBeInTheDocument();
    expect(router.state.location.search).not.toContain('priority');
    expect(router.state.location.search).toContain('from=2026-09-01');
    expect(router.state.location.search).toContain(`teamId=${TEAM_ID}`);
  });
  it('names which set filters stay on a tab change and which stay only here', async () => {
    mockApi(routes());
    renderRoute(`/reports/incidents?${RANGE}&priority=p1&teamId=${TEAM_ID}`);
    expect(await screen.findByText(/Başka sekmeye geçince kalanlar: .*Başlangıç tarihi.*Ekip/)).toBeInTheDocument();
    expect(screen.getByText(/Başka sekmeye geçince kalanlar: .*Öncelik/)).toBeInTheDocument();
    expect(screen.getByText(/geçişte düşer: yok\./)).toBeInTheDocument();
  });

  it('keeps the filter panel visible on every tab, also while a report fails to load', async () => {
    mockApi({ ...routes(), 'GET /api/v1/reports/transfers': { status: 500, body: { code: 'server_error' } } });
    const { router } = renderRoute('/reports/incidents');
    const tabs = ['incidents', 'requests', 'operations', 'transfers', 'assets', 'warranty', 'changes', 'tasks', 'problems', 'licences'];
    for (const tab of tabs) {
      await router.navigate(`/reports/${tab}`);
      await waitFor(() => expect(router.state.location.pathname).toBe(`/reports/${tab}`));
      await waitFor(() => expect(screen.getByText(/Bu sekmede geçerli filtreler:/)).toBeInTheDocument());
    }
    await router.navigate('/reports/transfers');
    expect(await screen.findByRole('button', { name: 'Yeniden dene' })).toBeInTheDocument();
    expect(screen.getByText(/Bu sekmede geçerli filtreler:/)).toBeInTheDocument();
  });
});
