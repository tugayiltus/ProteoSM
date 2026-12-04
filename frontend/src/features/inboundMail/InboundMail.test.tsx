import { screen, waitFor, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { ADMIN_ME, IT_ME, mockApi } from '../../test/mockApi';
import { renderRoute } from '../../test/renderRoute';

import type { InboundMessageDetail, InboundMessageItem } from './api';

const LIST = '/api/v1/inbound-mail';
const ID = '00000000-0000-7000-8000-0000000000a1';
const DETAIL = `${LIST}/${ID}`;

const ITEM: InboundMessageItem = {
  id: ID,
  fromAddress: 'ali@sirket.com',
  fromName: 'Ali Veli',
  subject: 'Re: Yazıcı çalışmıyor',
  receivedAt: '2026-12-04T08:00:00Z',
  status: 'review',
  reason: 'not_verified',
  ticketNumber: 'INC-2026-000010',
  attachmentCount: 0,
};

const MESSAGE: InboundMessageDetail = {
  ...ITEM,
  senderName: 'Ali Veli',
  body: 'Hâlâ çalışmıyor.',
  originalText: 'Hâlâ çalışmıyor.\n\n> eski yazı',
  handledByName: null,
  handledAt: null,
  discardNote: null,
  version: 3,
};

const page = (items: InboundMessageItem[]) => ({ items, page: 1, pageSize: 20, totalCount: items.length });

describe('Inbound mail review queue', () => {
  it('lists the messages that wait for review and asks the server for that status', async () => {
    const api = mockApi({
      'GET /api/v1/auth/me': { status: 200, body: IT_ME },
      [`GET ${LIST}`]: { status: 200, body: page([ITEM]) },
    } as never);
    renderRoute('/inbound-mail');

    const table = await screen.findByRole('table', { name: 'Gelen e-postalar' });
    expect(within(table).getByRole('link', { name: 'Re: Yazıcı çalışmıyor' })).toBeInTheDocument();
    expect(within(table).getByText('Ali Veli <ali@sirket.com>')).toBeInTheDocument();
    expect(within(table).getByText('Gönderen doğrulanamadı')).toBeInTheDocument();
    const listCall = api.calls.find((call) => call.method === 'GET' && new URL(call.url).pathname === LIST);
    expect(new URL(listCall?.url ?? '').searchParams.get('status')).toBe('review');
  });

  it('tells staff outside the intake team that the queue is not theirs', async () => {
    mockApi({
      'GET /api/v1/auth/me': { status: 200, body: IT_ME },
      [`GET ${LIST}`]: { status: 404, body: { code: 'not_found' } },
    } as never);
    renderRoute('/inbound-mail');

    expect(await screen.findByText('Bu kuyruğu yalnızca yöneticiler ve kayıt alan ekipteki IT personeli görür.')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });
});

describe('Inbound message', () => {
  it('shows the reply and attaches it to the ticket number given', async () => {
    let posted: unknown;
    mockApi({
      'GET /api/v1/auth/me': { status: 200, body: IT_ME },
      [`GET ${DETAIL}`]: { status: 200, body: MESSAGE },
      [`POST ${DETAIL}/attach`]: async (request: Request) => {
        posted = await request.json();
        return { status: 200, body: { ...MESSAGE, status: 'attached', reason: null } };
      },
    } as never);
    const { user } = renderRoute(`/inbound-mail/${ID}`);

    expect(await screen.findByRole('heading', { name: 'Re: Yazıcı çalışmıyor', level: 1 })).toBeInTheDocument();
    expect(screen.getByText('> eski yazı')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'INC-2026-000010' })).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Kayda ekle' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'Ekle' }));

    await waitFor(() => expect(posted).toEqual({ ticketNumber: 'INC-2026-000010', version: 3 }));
  });

  it('needs a note to discard and offers no action once the message is handled', async () => {
    let posted: unknown;
    let current = MESSAGE;
    mockApi({
      'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME },
      [`GET ${DETAIL}`]: () => ({ status: 200, body: current }),
      [`POST ${DETAIL}/discard`]: async (request: Request) => {
        posted = await request.json();
        current = { ...MESSAGE, status: 'discarded', discardNote: 'Reklam' };
        return { status: 200, body: current };
      },
    } as never);
    const { user } = renderRoute(`/inbound-mail/${ID}`);

    await user.click(await screen.findByRole('button', { name: 'Reddet' }));
    const dialog = await screen.findByRole('dialog');
    const confirm = within(dialog).getByRole('button', { name: 'Reddet' });
    expect(confirm).toHaveAttribute('aria-disabled', 'true');
    await user.type(within(dialog).getByLabelText('Neden reddediliyor?'), 'Reklam');
    await user.click(confirm);

    await waitFor(() => expect(posted).toEqual({ note: 'Reklam', version: 3 }));
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Kayda ekle' })).not.toBeInTheDocument());
    expect(screen.getByText('Reklam')).toBeInTheDocument();
  });
});
