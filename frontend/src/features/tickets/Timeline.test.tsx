import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { AstryxProvider } from '../../shared/ui/AstryxProvider';

import type { TimelineItem } from './api';
import { Timeline } from './Timeline';

const OCCURRED_AT = '2026-12-03T09:00:00Z';

const routed = (id: string, data: unknown): TimelineItem => ({
  id,
  kind: 'routed',
  visibility: 'internal',
  actorName: 'Ayşe Kaya',
  data,
  occurredAt: OCCURRED_AT,
});

describe('Timeline', () => {
  it('says whether the service team or the default team took a routed ticket', () => {
    render(
      <AstryxProvider>
        <Timeline
          events={[
            routed('e1', { routedBy: 'service', reason: null, teamId: 't1' }),
            routed('e2', { routedBy: 'default', reason: 'team_empty', teamId: 't2' }),
          ]}
        />
      </AstryxProvider>,
    );

    expect(screen.getByText('Hizmetin ekibine yönlendirildi')).toBeInTheDocument();
    expect(screen.getByText('Varsayılan ekibe gönderildi (hizmetin ekibinde aktif üye yok)')).toBeInTheDocument();
  });

  it('names the escalation contact and shows the delivery state with the skip reason', () => {
    const escalated = (id: string, deliveryStatus: string, reason: string | null): TimelineItem => ({
      id,
      kind: 'sla_escalated',
      visibility: 'internal',
      actorName: null,
      data: { metric: 'resolution', recipientName: 'Mehmet Demir', reason, outboxEventId: id },
      occurredAt: OCCURRED_AT,
      deliveryStatus,
    });
    render(
      <AstryxProvider>
        <Timeline events={[escalated('e1', 'sent', null), escalated('e2', 'skipped', 'contact_inactive'), escalated('e3', 'failed', null)]} />
      </AstryxProvider>,
    );

    expect(screen.getAllByText('Eskalasyon bildirimi: Mehmet Demir')).toHaveLength(3);
    expect(screen.getByText('Gönderildi')).toBeInTheDocument();
    expect(screen.getByText('Atlandı: alıcı pasif')).toBeInTheDocument();
    expect(screen.getByText('Hata')).toBeInTheDocument();
  });
});
