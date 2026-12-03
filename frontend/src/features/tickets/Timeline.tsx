/**
 * @input The events of a ticket.
 * @output The ticket history, newest last, with internal events marked and the escalation delivery state.
 * @position Ticket detail page.
 */
import { HStack } from '@astryxdesign/core/HStack';
import { List, ListItem } from '@astryxdesign/core/List';
import { Token } from '@astryxdesign/core/Token';
import { useTranslation } from 'react-i18next';

import { EmptyState } from '../../shared/feedback/States';
import { formatDateTime } from '../../shared/lib/format';

import type { TimelineItem } from './api';

const META_SEPARATOR = ' · ';
const ROUTING_REASONS = ['service_missing', 'service_inactive', 'team_inactive', 'team_empty'] as const;
type RoutingReason = (typeof ROUTING_REASONS)[number];
const ESCALATION_REASONS = ['contact_inactive', 'contact_no_access'] as const;
const DELIVERY_COLORS = { queued: 'gray', sent: 'green', failed: 'red', skipped: 'orange' } as const;
type DeliveryStatus = keyof typeof DELIVERY_COLORS;

function field(data: unknown, key: string): unknown {
  return typeof data === 'object' && data !== null && key in data ? (data as Record<string, unknown>)[key] : null;
}

/** The fallback reason of a `routed` event, or null when the service's team took the ticket (ADR-0049). */
function routingReason(data: unknown): RoutingReason | null {
  const reason = field(data, 'reason');
  return ROUTING_REASONS.find((r) => r === reason) ?? null;
}

/** Delivery state of an `sla_escalated` event, as the timeline API reports it (ADR-0051). */
function deliveryStatus(status: string | null | undefined): DeliveryStatus | null {
  return status != null && status in DELIVERY_COLORS ? (status as DeliveryStatus) : null;
}

function EscalationStatus({ event }: { event: TimelineItem }) {
  const { t } = useTranslation('tickets');
  const status = deliveryStatus(event.deliveryStatus);
  if (status === null) {
    return null;
  }
  const reason = ESCALATION_REASONS.find((r) => r === field(event.data, 'reason'));
  const text = t(`escalation.statuses.${status}`);
  return <Token size="sm" color={DELIVERY_COLORS[status]} label={reason ? `${text}: ${t(`escalation.reasons.${reason}`)}` : text} />;
}

export function Timeline({ events }: { events: readonly TimelineItem[] }) {
  const { t } = useTranslation('tickets');
  const label = (event: TimelineItem) => {
    if (event.kind === 'sla_escalated') {
      const name = field(event.data, 'recipientName');
      return typeof name === 'string' ? t('escalation.label', { name }) : t(`events.${event.kind}`);
    }
    if (event.kind !== 'routed') {
      return t(`events.${event.kind}`);
    }
    const reason = routingReason(event.data);
    return reason === null ? t('routing.service') : t('routing.default', { reason: t(`routing.reasons.${reason}`) });
  };
  if (events.length === 0) {
    return <EmptyState />;
  }
  return (
    <List listStyle="decimal" density="compact" aria-label={t('detail.timeline')}>
      {events.map((event) => (
        <ListItem
          key={event.id}
          label={
            <HStack gap={1} vAlign="center" wrap="wrap">
              {label(event)}
              {event.kind === 'sla_escalated' && <EscalationStatus event={event} />}
              {event.visibility === 'internal' && <Token size="sm" color="yellow" label={t('detail.internal')} />}
            </HStack>
          }
          description={[formatDateTime(event.occurredAt), event.actorName].filter(Boolean).join(META_SEPARATOR)}
        />
      ))}
    </List>
  );
}
