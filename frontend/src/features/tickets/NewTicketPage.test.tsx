import { screen, waitFor } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { LOCATIONS } from '../../test/assetData';
import { findFieldMessages } from '../../test/fieldMessages';
import { EMPLOYEE_ME, IT_ME, mockApi } from '../../test/mockApi';
import { renderRoute } from '../../test/renderRoute';
import { chooseOption, findSelect } from '../../test/select';
import { INCIDENT } from '../../test/ticketData';

const referenceRoutes = {
  'GET /api/v1/auth/me': { status: 200, body: EMPLOYEE_ME },
  'GET /api/v1/reference/locations': { status: 200, body: LOCATIONS },
  'GET /api/v1/reference/categories': { status: 200, body: [{ id: 'c-1', path: 'Donanım', parentId: null }] },
  'GET /api/v1/reference/request-types': {
    status: 200,
    body: [
      { id: 'rt-1', name: 'Yeni dizüstü', requiresApproval: true },
      { id: 'rt-2', name: 'Yazılım kurulumu', requiresApproval: false },
    ],
  },
  'GET /api/v1/reference/service-options': { status: 200, body: [] },
};

const LAPTOP_OPTION = { id: 'so-1', title: 'Yeni bilgisayar', summary: 'İşe yeni başlayan için dizüstü', requestTypeId: 'rt-1', requestTypeName: 'Yeni dizüstü', requiresApproval: true };
const OPTION_LABEL = /^Ne lazım\?/;
const CREATED_REQUEST = { ...INCIDENT, number: 'REQ-2026-000001', kind: 'request' };

describe('incident device', () => {
  it('offers only my assigned devices, optional, and sends the chosen one', async () => {
    let posted: { assetId?: string | null } = {};
    mockApi({
      ...referenceRoutes,
      'GET /api/v1/me/assets': { status: 200, body: [{ id: 'a-1', assetTag: 'ASSET-2026-0001', type: 'laptop', brand: 'Lenovo', model: 'T14', serialNumber: null, assignedAt: '2026-09-01T08:00:00Z' }] },
      'POST /api/v1/tickets/incidents': async (request) => {
        posted = (await request.json()) as { assetId?: string | null };
        return { status: 201, body: INCIDENT };
      },
      [`GET /api/v1/tickets/${INCIDENT.number}`]: { status: 200, body: INCIDENT },
    });
    const { user } = renderRoute('/tickets/new/incident');
    await screen.findByRole('combobox', { name: 'İlgili cihaz' });
    await chooseOption(user, 'İlgili cihaz', 'ASSET-2026-0001 · Lenovo T14');
    await user.type(screen.getByLabelText(/^Konu/), 'Ekran kırık');
    await user.type(screen.getByLabelText(/^Açıklama/), 'Açılmıyor, siyah ekran.');
    await user.click(screen.getByRole('button', { name: 'Arıza bildir' }));
    await waitFor(() => expect(posted.assetId).toBe('a-1'));
  });

  it('does not offer a device on a request', async () => {
    mockApi({ ...referenceRoutes, 'GET /api/v1/me/assets': { status: 200, body: [] } });
    renderRoute('/tickets/new/request');
    await screen.findByLabelText(/^Konu/);
    expect(screen.queryByLabelText('İlgili cihaz')).not.toBeInTheDocument();
  });
});

describe('NewTicketPage', () => {
  it('validates, creates an incident, uploads the files and opens the ticket', async () => {
    let posted: unknown;
    let uploadType: string | null = null;
    mockApi({
      ...referenceRoutes,
      'POST /api/v1/tickets/incidents': async (request) => {
        posted = await request.json();
        return { status: 201, body: INCIDENT };
      },
      [`POST /api/v1/tickets/${INCIDENT.number}/comments`]: (request) => {
        uploadType = request.headers.get('content-type');
        return { status: 201, body: {} };
      },
      [`GET /api/v1/tickets/${INCIDENT.number}`]: { status: 200, body: INCIDENT },
    });
    const { user, router } = renderRoute('/tickets/new/incident');

    await user.click(await screen.findByRole('button', { name: 'Arıza bildir' }));
    expect(await findFieldMessages('Bu alan zorunludur.')).toHaveLength(2);
    await user.type(screen.getByLabelText(/^Konu/), 'Yazıcı çalışmıyor');
    await user.type(screen.getByLabelText(/^Açıklama/), 'Kağıt sıkışıyor');
    await chooseOption(user, 'Kategori', 'Donanım');
    await user.upload(screen.getByLabelText(/Dosya ekle/, { selector: 'input[type="file"]' }), new File([new Uint8Array([0x89, 0x50])], 'ekran.png', { type: 'image/png' }));
    await user.click(screen.getByRole('button', { name: 'Arıza bildir' }));

    await waitFor(() => expect(router.state.location.pathname).toBe(`/tickets/${INCIDENT.number}`));
    expect(posted).toEqual({ subject: 'Yazıcı çalışmıyor', description: 'Kağıt sıkışıyor', categoryId: 'c-1', locationId: null, assetId: null });
    expect(uploadType).toMatch(/^multipart\/form-data/);
  });

  it('asks for a request type and explains when approval is needed', async () => {
    let posted: unknown;
    mockApi({
      ...referenceRoutes,
      'POST /api/v1/tickets/requests': async (request) => {
        posted = await request.json();
        return { status: 201, body: { ...INCIDENT, number: 'REQ-2026-000001', kind: 'request' } };
      },
      'GET /api/v1/tickets/REQ-2026-000001': { status: 200, body: { ...INCIDENT, number: 'REQ-2026-000001', kind: 'request' } },
    });
    const { user, router } = renderRoute('/tickets/new/request');

    await chooseOption(user, /^Talep tipi/, 'Yeni dizüstü');
    expect(screen.getByText('Bu talep yöneticinizin onayından sonra işleme alınır.')).toBeInTheDocument();
    await user.type(screen.getByLabelText(/^Konu/), 'Yeni cihaz');
    await user.type(screen.getByLabelText(/^Açıklama/), 'Göreve başlıyorum');
    await user.click(screen.getByRole('button', { name: 'Talep oluştur' }));

    await waitFor(() => expect(router.state.location.pathname).toBe('/tickets/REQ-2026-000001'));
    expect(posted).toEqual({ subject: 'Yeni cihaz', description: 'Göreve başlıyorum', categoryId: null, locationId: null, requestTypeId: 'rt-1', serviceOptionId: null });
  });
});

describe('service options on a new request', () => {
  const optionRoutes = (onPost: (body: unknown) => void, options: unknown[] = [LAPTOP_OPTION]) => ({
    ...referenceRoutes,
    'GET /api/v1/reference/service-options': { status: 200, body: options },
    'POST /api/v1/tickets/requests': async (request: Request) => {
      onPost(await request.json());
      return { status: 201, body: CREATED_REQUEST };
    },
    'GET /api/v1/tickets/REQ-2026-000001': { status: 200, body: CREATED_REQUEST },
  });

  it('preselects the request type from the chosen option and shows the approval hint', async () => {
    mockApi(optionRoutes(() => undefined));
    const { user } = renderRoute('/tickets/new/request');

    await chooseOption(user, OPTION_LABEL, 'Yeni bilgisayar');

    expect(await findSelect(/^Talep tipi/)).toHaveTextContent('Yeni dizüstü');
    expect(screen.getByText('İşe yeni başlayan için dizüstü')).toBeInTheDocument();
    expect(screen.getByText('Bu talep yöneticinizin onayından sonra işleme alınır.')).toBeInTheDocument();
  });

  it('sends the option id with the request', async () => {
    let posted: unknown;
    mockApi(optionRoutes((body) => (posted = body)));
    const { user, router } = renderRoute('/tickets/new/request');

    await chooseOption(user, OPTION_LABEL, 'Yeni bilgisayar');
    await user.type(screen.getByLabelText(/^Konu/), 'Yeni cihaz');
    await user.type(screen.getByLabelText(/^Açıklama/), 'Göreve başlıyorum');
    await user.click(screen.getByRole('button', { name: 'Talep oluştur' }));

    await waitFor(() => expect(router.state.location.pathname).toBe('/tickets/REQ-2026-000001'));
    expect(posted).toEqual({ subject: 'Yeni cihaz', description: 'Göreve başlıyorum', categoryId: null, locationId: null, requestTypeId: 'rt-1', serviceOptionId: 'so-1' });
  });

  it('clears the option when the request type is changed by hand', async () => {
    let posted: unknown;
    mockApi(optionRoutes((body) => (posted = body)));
    const { user, router } = renderRoute('/tickets/new/request');

    await chooseOption(user, OPTION_LABEL, 'Yeni bilgisayar');
    await chooseOption(user, /^Talep tipi/, 'Yazılım kurulumu');
    expect(await findSelect(OPTION_LABEL)).toHaveTextContent('Diğer (talep tipini kendim seçeyim)');
    await user.type(screen.getByLabelText(/^Konu/), 'Program');
    await user.type(screen.getByLabelText(/^Açıklama/), 'Kurulum lazım');
    await user.click(screen.getByRole('button', { name: 'Talep oluştur' }));

    await waitFor(() => expect(router.state.location.pathname).toBe('/tickets/REQ-2026-000001'));
    expect(posted).toEqual({ subject: 'Program', description: 'Kurulum lazım', categoryId: null, locationId: null, requestTypeId: 'rt-2', serviceOptionId: null });
  });

  it('says when the chosen option was deactivated meanwhile and reloads the options', async () => {
    let optionLoads = 0;
    mockApi({
      ...optionRoutes(() => undefined),
      'GET /api/v1/reference/service-options': () => {
        optionLoads += 1;
        return { status: 200, body: [LAPTOP_OPTION] };
      },
      'POST /api/v1/tickets/requests': { status: 409, body: { code: 'tickets.service_option_inactive' } },
    });
    const { user } = renderRoute('/tickets/new/request');

    await chooseOption(user, OPTION_LABEL, 'Yeni bilgisayar');
    await user.type(screen.getByLabelText(/^Konu/), 'Yeni cihaz');
    await user.type(screen.getByLabelText(/^Açıklama/), 'Göreve başlıyorum');
    await user.click(screen.getByRole('button', { name: 'Talep oluştur' }));

    expect(await screen.findByText('Seçilen hizmet seçeneği artık kullanılmıyor. Listeden başka bir seçenek seçin.')).toBeInTheDocument();
    expect(screen.queryByText('Seçilen kayıt pasif ya da bulunamadı.')).not.toBeInTheDocument();
    await waitFor(() => expect(optionLoads).toBe(2));
    expect(await findSelect(OPTION_LABEL)).toHaveTextContent('Diğer (talep tipini kendim seçeyim)');
  });

  it('hides the picker when there are no options', async () => {
    mockApi(optionRoutes(() => undefined, []));
    renderRoute('/tickets/new/request');

    await findSelect(/^Talep tipi/);
    expect(screen.queryByText(OPTION_LABEL)).not.toBeInTheDocument();
  });

  it('hides the picker on a new incident', async () => {
    mockApi({ ...optionRoutes(() => undefined), 'GET /api/v1/me/assets': { status: 200, body: [] } });
    renderRoute('/tickets/new/incident');

    await screen.findByLabelText(/^Konu/);
    expect(screen.queryByText(OPTION_LABEL)).not.toBeInTheDocument();
  });
});

describe('incident from a scanned device label', () => {
  const SCANNED = { id: 'a-9', assetTag: 'ASSET-2026-0009', type: 'desktop', brand: 'HP', model: 'ProDesk 400', canReport: true };
  const scanRoutes = (scan: unknown, status = 200) => ({
    ...referenceRoutes,
    'GET /api/v1/me/assets': { status: 200, body: [] },
    [`GET /api/v1/scan/assets/${SCANNED.id}`]: { status, body: scan },
  });

  it('chooses the scanned device even when it is not mine and sends it', async () => {
    let posted: { assetId?: string | null } = {};
    mockApi({
      ...scanRoutes(SCANNED),
      'POST /api/v1/tickets/incidents': async (request) => {
        posted = (await request.json()) as { assetId?: string | null };
        return { status: 201, body: INCIDENT };
      },
      [`GET /api/v1/tickets/${INCIDENT.number}`]: { status: 200, body: INCIDENT },
    });
    const { user } = renderRoute(`/tickets/new/incident?asset=${SCANNED.id}`);
    const device = await screen.findByRole('combobox', { name: 'İlgili cihaz' });
    // The option appears once the scanned device has loaded.
    await waitFor(() => expect(device).toHaveTextContent('ASSET-2026-0009 · HP ProDesk 400'));
    await user.type(screen.getByLabelText(/^Konu/), 'Yazıcı');
    await user.type(screen.getByLabelText(/^Açıklama/), 'Kağıt sıkışıyor.');
    await user.click(screen.getByRole('button', { name: 'Arıza bildir' }));
    await waitFor(() => expect(posted.assetId).toBe(SCANNED.id));
  });

  it('says a lost or retired device cannot be reported and sends no device', async () => {
    let posted: { assetId?: string | null } = {};
    mockApi({
      ...scanRoutes({ ...SCANNED, canReport: false }),
      'POST /api/v1/tickets/incidents': async (request) => {
        posted = (await request.json()) as { assetId?: string | null };
        return { status: 201, body: INCIDENT };
      },
      [`GET /api/v1/tickets/${INCIDENT.number}`]: { status: 200, body: INCIDENT },
    });
    const { user } = renderRoute(`/tickets/new/incident?asset=${SCANNED.id}`);
    expect(await screen.findByText('Bu cihaz için arıza kaydı açılamaz.')).toBeInTheDocument();
    await user.type(screen.getByLabelText(/^Konu/), 'Yazıcı');
    await user.type(screen.getByLabelText(/^Açıklama/), 'Kağıt sıkışıyor.');
    await user.click(screen.getByRole('button', { name: 'Arıza bildir' }));
    await waitFor(() => expect(posted.assetId).toBeNull());
  });

  it('says so when the scanned device does not exist', async () => {
    mockApi(scanRoutes({ code: 'not_found' }, 404));
    renderRoute(`/tickets/new/incident?asset=${SCANNED.id}`);
    expect(await screen.findByText('Cihaz bulunamadı.')).toBeInTheDocument();
    expect(screen.getByLabelText(/^Konu/)).toBeEnabled();
  });

  it('leaves the device field empty when the scanned device cannot be used', async () => {
    mockApi(scanRoutes({ code: 'not_found' }, 404));
    renderRoute(`/tickets/new/incident?asset=${SCANNED.id}`);
    await screen.findByText('Cihaz bulunamadı.');
    expect(screen.getByRole('combobox', { name: 'İlgili cihaz' })).toHaveTextContent('Cihaz seçmeyin');
  });

  it('does not call a server failure "not found"', async () => {
    mockApi(scanRoutes({ code: 'internal' }, 500));
    renderRoute(`/tickets/new/incident?asset=${SCANNED.id}`);
    expect(await screen.findByText('Okutulan cihaz yüklenemedi. Cihazı açıklamada belirtin.')).toBeInTheDocument();
    expect(screen.queryByText('Cihaz bulunamadı.')).not.toBeInTheDocument();
  });
});

describe('scan route', () => {
  it('opens the device for IT staff', async () => {
    mockApi({ 'GET /api/v1/auth/me': { status: 200, body: IT_ME } } as never);
    const { router } = renderRoute('/scan/asset/a-9');
    await waitFor(() => expect(router.state.location.pathname).toBe('/assets/a-9'));
  });

  it('opens a prefilled incident for employees', async () => {
    mockApi({ ...referenceRoutes, 'GET /api/v1/me/assets': { status: 200, body: [] } } as never);
    const { router } = renderRoute('/scan/asset/a-9');
    await waitFor(() => expect(router.state.location.pathname).toBe('/tickets/new/incident'));
    expect(router.state.location.search).toBe('?asset=a-9');
  });
  it('names the primary action after the kind and hints what to write', async () => {
    mockApi({ ...referenceRoutes, 'GET /api/v1/me/assets': { status: 200, body: [] } });
    renderRoute('/tickets/new/incident');
    expect(await screen.findByRole('button', { name: 'Arıza bildir' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Gönder' })).not.toBeInTheDocument();
    expect(screen.getByText('Neyi yaparken sorun oldu? Varsa hata mesajını yazın.')).toBeInTheDocument();
  });

  it('carries subject and description to the other kind and drops kind specific choices', async () => {
    mockApi({ ...referenceRoutes, 'GET /api/v1/me/assets': { status: 200, body: [] } });
    const { user, router } = renderRoute('/tickets/new/incident');
    await user.type(await screen.findByLabelText(/^Konu/), 'Ekran kırık');
    await user.type(screen.getByLabelText(/^Açıklama/), 'Siyah ekran.');
    await user.click(screen.getByRole('button', { name: 'Bunun yerine talep oluştur' }));
    await waitFor(() => expect(router.state.location.pathname).toBe('/tickets/new/request'));
    expect(await screen.findByLabelText(/^Konu/)).toHaveValue('Ekran kırık');
    expect(screen.getByLabelText(/^Açıklama/)).toHaveValue('Siyah ekran.');
    // Under load the request form can finish its render after the carried fields show.
    await user.click(await screen.findByRole('button', { name: 'Talep oluştur' }));
    // The request type is not carried over, so the request cannot be sent without choosing one.
    expect(router.state.location.pathname).toBe('/tickets/new/request');
  });
  const categoryRoutes = () => ({
    ...referenceRoutes,
    'GET /api/v1/me/assets': { status: 200, body: [] },
    'GET /api/v1/reference/categories': (request: Request) => ({
      status: 200,
      body:
        new URL(request.url).searchParams.get('kind') === 'incident'
          ? [{ id: 'c-1', path: 'Donanım', parentId: null }, { id: 'c-2', path: 'Arıza', parentId: null }]
          : [{ id: 'c-1', path: 'Donanım', parentId: null }],
    }),
  });

  it('keeps the category on a kind switch when the other kind offers it', async () => {
    mockApi(categoryRoutes());
    const { user, router } = renderRoute('/tickets/new/incident');
    await chooseOption(user, 'Kategori', 'Donanım');
    await user.click(screen.getByRole('button', { name: 'Bunun yerine talep oluştur' }));
    await waitFor(() => expect(router.state.location.pathname).toBe('/tickets/new/request'));
    await waitFor(async () => expect(await findSelect('Kategori')).toHaveTextContent('Donanım'));
    expect(screen.queryByText('Seçtiğiniz kategori bu türde yok. Yeniden seçin.')).not.toBeInTheDocument();
  });

  it('clears a category the other kind does not offer and says so', async () => {
    mockApi(categoryRoutes());
    const { user } = renderRoute('/tickets/new/incident');
    await chooseOption(user, 'Kategori', 'Arıza');
    await user.click(screen.getByRole('button', { name: 'Bunun yerine talep oluştur' }));
    expect(await screen.findByText('Seçtiğiniz kategori bu türde yok. Yeniden seçin.')).toBeInTheDocument();
    expect(await findSelect('Kategori')).not.toHaveTextContent('Arıza');
  });
});
