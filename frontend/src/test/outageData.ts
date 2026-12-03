import type { OutageDetail, OutageListItem } from '../features/outages/api';

import { IT_ME } from './mockApi';
import { TEAMS } from './taskData';

export const OUTAGE: OutageDetail = {
  id: 'out-1',
  serviceId: 'svc-1',
  serviceName: 'E-posta',
  status: 'active',
  startedAt: '2026-12-04T08:00:00Z',
  endedAt: null,
  coordinatorId: IT_ME.id,
  coordinatorName: 'Can Demir',
  coordinatorIsActive: true,
  locationId: null,
  locationName: null,
  internalNote: 'Sağlayıcı arandı',
  publicText: 'E-posta gönderilemiyor; çalışıyoruz.',
  updatedAt: '2026-12-04T08:30:00Z',
  version: 4,
  canWrite: true,
  updates: [{ id: 'upd-1', text: 'Yedek hat açıldı', authorName: 'Can Demir', createdAt: '2026-12-04T08:30:00Z' }],
  tickets: [
    { number: 'INC-2026-000010', subject: 'Posta gelmiyor', status: 'open', priority: 'p1', linkedAt: '2026-12-04T08:00:00Z', canOpen: true },
    { number: 'INC-2026-000011', subject: 'Gizli kayıt', status: 'in_progress', priority: null, linkedAt: '2026-12-04T08:05:00Z', canOpen: false },
  ],
};

export const OUTAGE_ROW: OutageListItem = {
  id: OUTAGE.id,
  serviceId: OUTAGE.serviceId,
  serviceName: OUTAGE.serviceName,
  status: 'active',
  startedAt: OUTAGE.startedAt,
  endedAt: null,
  coordinatorName: OUTAGE.coordinatorName,
  locationName: null,
  updatedAt: OUTAGE.updatedAt,
  ticketCount: 2,
};

export function outageRoutes(outage: OutageDetail = OUTAGE, me: unknown = IT_ME, extra: Record<string, unknown> = {}) {
  return {
    'GET /api/v1/auth/me': { status: 200, body: me },
    [`GET /api/v1/outages/${outage.id}`]: { status: 200, body: outage },
    'GET /api/v1/reference/teams': { status: 200, body: TEAMS },
    'GET /api/v1/reference/locations': { status: 200, body: [] },
    ...extra,
  };
}
