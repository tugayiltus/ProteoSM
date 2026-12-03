import { screen, waitFor, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import type { components } from '../../shared/api/schema';
import { EMPLOYEE_ME, IT_ME, mockApi } from '../../test/mockApi';
import { renderRoute } from '../../test/renderRoute';
import { TEAMS } from '../../test/taskData';
import { detailRoutes, INCIDENT } from '../../test/ticketData';

import type { TicketDetail } from './api';

type KnownErrorSuggestion = components['schemas']['KnownErrorSuggestion'];

const PATH = `/tickets/${INCIDENT.number}`;
const SERVICE_ID = 'svc-vpn';
const ON_SERVICE: TicketDetail = { ...INCIDENT, service: { id: SERVICE_ID, name: 'VPN', isActive: true } };
const KNOWN_ERRORS_PATH = `/api/v1/tickets/${INCIDENT.number}/known-errors`;
const KNOWN_ERRORS_KEY = `GET ${KNOWN_ERRORS_PATH}`;
const PROBLEM_KEY = `GET /api/v1/tickets/${INCIDENT.number}/problem`;
const NOT_LINKED = { status: 204 };
const ARTICLE_ID = 'art-1';
const PUBLIC_ITEM: KnownErrorSuggestion = {
  number: 'PRB-2026-000041',
  title: 'İstemci sertifikası süresi doldu',
  impact: 'medium',
  workaround: 'Sertifikayı yenileyin',
  articleId: ARTICLE_ID,
  articleTitle: 'VPN sertifika',
  articleIsPublic: true,
};
const INTERNAL_ITEM: KnownErrorSuggestion = {
  number: 'PRB-2026-000037',
  title: 'VPN sabah kopuyor',
  impact: 'high',
  workaround: 'Gizli iç not',
  articleId: 'art-draft',
  articleTitle: 'Taslak',
  articleIsPublic: false,
};

function nth(items: HTMLElement[], index: number) {
  const item = items[index];
  if (item === undefined) {
    throw new Error(`No element at ${index}`);
  }
  return item;
}

const card = () => screen.findByRole('region', { name: 'Bilinen hatalar' });
const knownErrorLoads = (api: ReturnType<typeof mockApi>) =>
  api.calls.filter((c) => c.method === 'GET' && new URL(c.url).pathname === KNOWN_ERRORS_PATH).length;

function routes(ticket: TicketDetail = ON_SERVICE, extra: Record<string, unknown> = {}) {
  return {
    'GET /api/v1/auth/me': { status: 200, body: IT_ME },
    'GET /api/v1/reference/teams': { status: 200, body: TEAMS },
    ...detailRoutes(ticket),
    [PROBLEM_KEY]: NOT_LINKED,
    [KNOWN_ERRORS_KEY]: { status: 200, body: { total: 2, items: [PUBLIC_ITEM, INTERNAL_ITEM] } },
    ...extra,
  };
}

describe('Ticket known errors card', () => {
  it('lists known errors of the service with impact and workaround', async () => {
    mockApi(routes() as never);
    renderRoute(PATH);

    const region = await card();
    expect(await within(region).findByRole('link', { name: `${PUBLIC_ITEM.number} · ${PUBLIC_ITEM.title}` })).toHaveAttribute('href', `/problems/${PUBLIC_ITEM.number}`);
    expect(within(region).getByText('Geçici çözüm: Sertifikayı yenileyin')).toBeInTheDocument();
    expect(within(region).getByText('Etki: Yüksek')).toBeInTheDocument();
  });

  it('adds only the published article link to the public reply, never the workaround', async () => {
    mockApi(routes() as never);
    const { user } = renderRoute(PATH);

    const region = await card();
    const buttons = await within(region).findAllByRole('button', { name: 'Yanıta ekle' });
    expect(nth(buttons, 1)).toHaveAttribute('aria-disabled', 'true');
    await user.click(nth(buttons, 1));
    const body = screen.getByLabelText('Mesajınız');
    expect(body).toHaveValue('');

    await user.click(nth(buttons, 0));

    await waitFor(() => expect(body).toHaveValue(`VPN sertifika: /kb/${ARTICLE_ID}`));
    expect(body).toHaveFocus();
    expect((body as HTMLTextAreaElement).value).not.toContain(INTERNAL_ITEM.workaround);
  });

  it('links the incident to a suggested problem', async () => {
    let posted: unknown;
    mockApi(
      routes(ON_SERVICE, {
        [`POST /api/v1/problems/${PUBLIC_ITEM.number}/tickets`]: async (request: Request) => {
          posted = await request.json();
          return { status: 201, body: [] };
        },
      }) as never,
    );
    const { user } = renderRoute(PATH);

    const region = await card();
    await user.click(nth(await within(region).findAllByRole('button', { name: 'Probleme bağla' }), 0));

    await waitFor(() => expect(posted).toEqual({ ticketNumber: INCIDENT.number }));
  });

  it('shows the current link instead of link buttons when the incident has a problem', async () => {
    mockApi(
      routes(ON_SERVICE, {
        [PROBLEM_KEY]: { status: 200, body: { number: PUBLIC_ITEM.number, title: PUBLIC_ITEM.title, status: 'known_error', workaround: null, ownerTeamName: 'Ağ' } },
      }) as never,
    );
    renderRoute(PATH);

    const region = await card();
    expect(await within(region).findByText('Bağlı')).toBeInTheDocument();
    expect(within(region).queryByRole('button', { name: 'Probleme bağla' })).not.toBeInTheDocument();
  });

  it('links to the full list when there are more known errors', async () => {
    mockApi(routes(ON_SERVICE, { [KNOWN_ERRORS_KEY]: { status: 200, body: { total: 7, items: [PUBLIC_ITEM] } } }) as never);
    renderRoute(PATH);

    const region = await card();
    expect(await within(region).findByRole('link', { name: 'Tümünü göster (7)' })).toHaveAttribute(
      'href',
      `/problems?serviceId=${SERVICE_ID}&status=known_error`,
    );
  });

  it('asks for a service and makes no request when the incident has none', async () => {
    const api = mockApi(routes(INCIDENT) as never);
    renderRoute(PATH);

    const region = await card();
    expect(within(region).getByText('Bilinen hataları görmek için arızaya bir hizmet seçin.')).toBeInTheDocument();
    expect(knownErrorLoads(api)).toBe(0);
  });

  it('is not shown to an employee and makes no request', async () => {
    const api = mockApi(routes(ON_SERVICE, { 'GET /api/v1/auth/me': { status: 200, body: EMPLOYEE_ME } }) as never);
    renderRoute(PATH);

    expect(await screen.findByRole('heading', { name: INCIDENT.subject })).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Bilinen hatalar' })).not.toBeInTheDocument();
    expect(knownErrorLoads(api)).toBe(0);
  });
});
