import { screen, waitFor, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { EMPLOYEE_ME, IT_ME, mockApi } from '../../test/mockApi';
import { OUTAGE, OUTAGE_ROW } from '../../test/outageData';
import { renderRoute } from '../../test/renderRoute';
import { SERVICE, serviceRoutes } from '../../test/serviceData';
import { TEAMS } from '../../test/taskData';
import { detailRoutes, INCIDENT } from '../../test/ticketData';
import type { TicketDetail } from '../tickets/api';

const OUTAGES_KEY = 'GET /api/v1/outages';
const TICKET_OUTAGE_KEY = `GET /api/v1/tickets/${INCIDENT.number}/outage`;
const NOT_LINKED = { status: 204 };
const P1_ON_SERVICE: TicketDetail = { ...INCIDENT, priority: 'p1', canWork: true, service: { id: SERVICE.id, name: SERVICE.name, isActive: true } };
const card = () => screen.findByRole('region', { name: 'Kritik kesinti' });

function ticketRoutes(ticket: TicketDetail, me: unknown, outage: unknown) {
  return {
    ...detailRoutes(ticket),
    'GET /api/v1/auth/me': { status: 200, body: me },
    'GET /api/v1/reference/teams': { status: 200, body: TEAMS },
    'GET /api/v1/reference/locations': { status: 200, body: [] },
    [TICKET_OUTAGE_KEY]: outage,
  } as never;
}

describe('Service outage card', () => {
  it('shows the active outage of the service', async () => {
    mockApi(serviceRoutes({ [OUTAGES_KEY]: { status: 200, body: [OUTAGE_ROW] } }) as never);
    renderRoute(`/services/${SERVICE.id}`);

    const region = await card();
    expect(await within(region).findByRole('link', { name: SERVICE.name })).toHaveAttribute('href', `/outages/${OUTAGE.id}`);
    expect(within(region).queryByRole('button', { name: 'Kesinti ilan et' })).not.toBeInTheDocument();
  });

  it('declares an outage on the service and opens it', async () => {
    let posted: unknown;
    mockApi(
      serviceRoutes({
        [OUTAGES_KEY]: { status: 200, body: [] },
        'GET /api/v1/reference/locations': { status: 200, body: [] },
        'POST /api/v1/outages': async (request: Request) => {
          posted = await request.json();
          return { status: 201, body: OUTAGE };
        },
        [`GET /api/v1/outages/${OUTAGE.id}`]: { status: 200, body: OUTAGE },
      }) as never,
    );
    const { user, router } = renderRoute(`/services/${SERVICE.id}`);

    const region = await card();
    await user.click(await within(region).findByRole('button', { name: 'Kesinti ilan et' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'İlan et' }));

    await waitFor(() => expect(router.state.location.pathname).toBe(`/outages/${OUTAGE.id}`));
    expect(posted).toMatchObject({ serviceId: SERVICE.id, coordinatorId: IT_ME.id });
  });
});

describe('Ticket outage card', () => {
  it('offers a declaration on an unlinked P1 incident with a service', async () => {
    mockApi(ticketRoutes(P1_ON_SERVICE, IT_ME, NOT_LINKED));
    renderRoute(`/tickets/${INCIDENT.number}`);

    const region = await card();
    expect(within(region).getByRole('button', { name: 'Kesinti ilan et' })).toBeInTheDocument();
  });

  it('shows the outage of a linked incident', async () => {
    mockApi(ticketRoutes({ ...INCIDENT, canWork: true }, IT_ME, { status: 200, body: OUTAGE_ROW }));
    renderRoute(`/tickets/${INCIDENT.number}`);

    const region = await card();
    expect(within(region).getByRole('link', { name: OUTAGE.serviceName })).toBeInTheDocument();
  });

  it('shows nothing on a P3 incident without an outage', async () => {
    const api = mockApi(ticketRoutes({ ...INCIDENT, canWork: true }, IT_ME, NOT_LINKED));
    renderRoute(`/tickets/${INCIDENT.number}`);

    await waitFor(() => expect(api.calls.some((c) => new URL(c.url).pathname.endsWith('/outage'))).toBe(true));
    expect(screen.queryByRole('region', { name: 'Kritik kesinti' })).not.toBeInTheDocument();
  });

  it('never asks for the outage of an employee', async () => {
    const api = mockApi(ticketRoutes(P1_ON_SERVICE, EMPLOYEE_ME, NOT_LINKED));
    renderRoute(`/tickets/${INCIDENT.number}`);

    expect(await screen.findByRole('heading', { level: 1 })).toBeInTheDocument();
    expect(api.calls.some((c) => new URL(c.url).pathname.endsWith('/outage'))).toBe(false);
  });
});
