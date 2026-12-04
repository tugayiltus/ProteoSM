import { screen, waitFor, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { ADMIN_ME, mockApi } from '../../test/mockApi';
import { OUTAGE, outageRoutes } from '../../test/outageData';
import { renderRoute } from '../../test/renderRoute';

import type { OutageDetail } from './api';

const PATH = `/outages/${OUTAGE.id}`;
const BASE = `/api/v1/outages/${OUTAGE.id}`;

describe('Outage detail', () => {
  it('shows the outage, hides incidents outside the scope and adds an update', async () => {
    let posted: unknown;
    mockApi(
      outageRoutes(OUTAGE, undefined, {
        [`POST ${BASE}/updates`]: async (request: Request) => {
          posted = await request.json();
          return { status: 200, body: OUTAGE };
        },
      }) as never,
    );
    const { user } = renderRoute(PATH);

    expect(await screen.findByRole('heading', { name: 'E-posta', level: 1 })).toBeInTheDocument();
    expect(screen.getByText('E-posta gönderilemiyor; çalışıyoruz.')).toBeInTheDocument();
    const tickets = screen.getByRole('list', { name: 'Bağlı arızalar' });
    expect(within(tickets).getByRole('link', { name: 'INC-2026-000010 · Posta gelmiyor' })).toBeInTheDocument();
    expect(within(tickets).queryByRole('link', { name: 'INC-2026-000011 · Gizli kayıt' })).not.toBeInTheDocument();
    expect(within(tickets).getByText('Erişiminiz yok')).toBeInTheDocument();
    expect(screen.getByText('Yedek hat açıldı')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Duyuru hazırla' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Güncelleme ekle' }));
    const dialog = await screen.findByRole('dialog');
    await user.type(within(dialog).getByLabelText('Güncelleme (yalnızca IT görür)'), 'Sağlayıcı döndü');
    await user.click(within(dialog).getByRole('button', { name: 'Ekle' }));

    await waitFor(() => expect(posted).toEqual({ text: 'Sağlayıcı döndü' }));
  });

  it('offers no write actions to staff outside the write rule', async () => {
    mockApi(outageRoutes({ ...OUTAGE, canWrite: false }) as never);
    renderRoute(PATH);

    expect(await screen.findByRole('heading', { name: 'E-posta', level: 1 })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Güncelleme ekle' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Kesintiyi bitir' })).not.toBeInTheDocument();
  });

  it('lets an admin prepare the announcement and reminds them of it when ending', async () => {
    let ended: unknown;
    const resolved: OutageDetail = { ...OUTAGE, status: 'resolved', endedAt: '2026-12-04T10:00:00Z' };
    let current = OUTAGE;
    mockApi(
      outageRoutes(OUTAGE, ADMIN_ME, {
        [`GET ${BASE}`]: () => ({ status: 200, body: current }),
        [`POST ${BASE}/end`]: async (request: Request) => {
          ended = await request.json();
          current = resolved;
          return { status: 200, body: resolved };
        },
      }) as never,
    );
    const { user } = renderRoute(PATH);

    const announce = await screen.findByRole('link', { name: 'Duyuru hazırla' });
    const href = new URL(announce.getAttribute('href') ?? '', window.location.origin);
    expect(href.pathname).toBe('/admin/announcements');
    expect(href.searchParams.get('title')).toBe('E-posta hizmetinde kesinti');
    expect(href.searchParams.get('body')).toBe(OUTAGE.publicText);

    await user.click(screen.getByRole('button', { name: 'Kesintiyi bitir' }));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Bağlı arızalar değişmez; her birini ayrıca tamamlayın.')).toBeInTheDocument();
    expect(within(dialog).getByText(/duyuruyu yönetim panelinden ayrıca bitirin/)).toBeInTheDocument();
    await user.click(within(dialog).getByRole('button', { name: 'Bitir' }));

    await waitFor(() => expect(ended).toEqual({ version: OUTAGE.version }));
    expect(await screen.findByText('Bitti')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Kesintiyi bitir' })).not.toBeInTheDocument();
  });
});
