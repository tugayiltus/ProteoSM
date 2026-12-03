/**
 * @input The events of a ticket.
 * @output The ticket history, newest last, with internal events marked.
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

/** The fallback reason of a `routed` event, or null when the service's team took the ticket (ADR-0049). */
function routingReason(data: unknown): RoutingReason | null {
  const reason = typeof data === 'object' && data !== null && 'reason' in data ? data.reason : null;
  return ROUTING_REASONS.find((r) => r === reason) ?? null;
}

export function Timeline({ events }: { events: readonly TimelineItem[] }) {
  const { t } = useTranslation('tickets');
  const label = (event: TimelineItem) => {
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
              {event.visibility === 'internal' && <Token size="sm" color="yellow" label={t('detail.internal')} />}
            </HStack>
          }
          description={[formatDateTime(event.occurredAt), event.actorName].filter(Boolean).join(META_SEPARATOR)}
        />
      ))}
    </List>
  );
}
