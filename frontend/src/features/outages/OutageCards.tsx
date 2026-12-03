/**
 * @input A service, an incident, or nothing (İş listem).
 * @output The "Kritik kesinti" card of a service and of an incident with "Kesinti ilan et", and the "Süren kesintiler" list.
 * @position Service detail side column, ticket detail main column (IT staff and admins), İş listem above the work list.
 */
import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useLocation, useNavigate } from 'react-router';

import { ErrorState } from '../../shared/feedback/States';
import { formatDateTime } from '../../shared/lib/format';
import { linkState } from '../../shared/navigation/returnTo';
import { StateLink } from '../../shared/navigation/StateLink';
import { SectionCard } from '../../shared/page/SectionCard';
import { outagePath } from '../../shared/routes';
import type { TicketDetail } from '../tickets/api';

import { ACTIVE_STATUS, useOutages, useTicketOutage, type OutageDetail, type OutageListItem, type TicketOutageItem } from './api';
import { OutageFormDialog } from './OutageFormDialog';
import { OutageStatusToken } from './OutageStatusToken';

const META_SEPARATOR = ' · ';
const INCIDENT_KIND: TicketDetail['kind'] = 'incident';
/** The UI offers a declaration on P1 incidents only; the API accepts any incident the viewer may work (ADR-0054). */
const DECLARE_PRIORITY: TicketDetail['priority'] = 'p1';

function OutageRow({ item }: { item: OutageListItem | TicketOutageItem }) {
  const { t } = useTranslation('services');
  const location = useLocation();
  return (
    <ListItem
      label={
        <StateLink href={outagePath(item.id)} state={linkState(location)}>
          {item.serviceName}
        </StateLink>
      }
      description={`${t('outages.card.coordinator')}: ${item.coordinatorName}${META_SEPARATOR}${t('outages.card.updatedAt')}: ${formatDateTime(item.updatedAt)}`}
      endContent={<OutageStatusToken status={item.status} />}
    />
  );
}

/** Opens the new outage after a declaration. */
function useOpenOutage() {
  const navigate = useNavigate();
  const location = useLocation();
  return (outage: OutageDetail) => void navigate(outagePath(outage.id), { state: linkState(location) });
}

/** The active outage of a service, or "Kesinti ilan et" on an active service. */
export function ServiceOutageCard({ service }: { service: { id: string; name: string; isActive: boolean } }) {
  const { t } = useTranslation('services');
  const outages = useOutages(ACTIVE_STATUS, service.id);
  const [isDeclaring, setIsDeclaring] = useState(false);
  const open = useOpenOutage();
  const items = outages.data ?? [];
  const canDeclare = outages.data !== undefined && items.length === 0 && service.isActive;
  return (
    <SectionCard
      title={t('outages.card.title')}
      emptyMessage={outages.data !== undefined && items.length === 0 ? t('outages.card.serviceNone') : undefined}
      actions={canDeclare && <Button label={t('outages.card.declare')} variant="secondary" size="sm" onClick={() => setIsDeclaring(true)} />}
    >
      {outages.isError && <ErrorState error={outages.error} onRetry={() => void outages.refetch()} />}
      {items.length > 0 && (
        <List density="compact" aria-label={t('outages.card.title')}>
          {items.map((item) => (
            <OutageRow key={item.id} item={item} />
          ))}
        </List>
      )}
      {isDeclaring && <OutageFormDialog service={service} onSaved={open} onClose={() => setIsDeclaring(false)} />}
    </SectionCard>
  );
}

/** The outage of an incident (IT staff and admins only); a P1 incident with a service offers a declaration. */
export function TicketOutageCard({ ticket, isStaff }: { ticket: TicketDetail; isStaff: boolean }) {
  const { t } = useTranslation('services');
  const shown = isStaff && ticket.kind === INCIDENT_KIND;
  const outage = useTicketOutage(ticket.number, shown);
  const [isDeclaring, setIsDeclaring] = useState(false);
  const open = useOpenOutage();
  if (!shown || outage.isPending) {
    return null;
  }

  const isUnlinked = outage.data === null;
  const service = ticket.service ?? null;
  const offersDeclare = isUnlinked && ticket.canWork && ticket.priority === DECLARE_PRIORITY;
  // A linked incident always shows its card; an unlinked one only when a declaration is on offer.
  if (isUnlinked && !offersDeclare) {
    return null;
  }

  return (
    <SectionCard
      title={t('outages.card.title')}
      emptyMessage={isUnlinked ? (service === null ? t('outages.card.ticketNoService') : t('outages.card.ticketNone')) : undefined}
      actions={
        offersDeclare &&
        service !== null && <Button label={t('outages.card.declare')} variant="secondary" size="sm" onClick={() => setIsDeclaring(true)} />
      }
    >
      {outage.isError && <ErrorState error={outage.error} onRetry={() => void outage.refetch()} />}
      {outage.data != null && (
        <List density="compact" aria-label={t('outages.card.title')}>
          <OutageRow item={outage.data} />
        </List>
      )}
      {isDeclaring && service !== null && (
        <OutageFormDialog service={service} ticketNumber={ticket.number} onSaved={open} onClose={() => setIsDeclaring(false)} />
      )}
    </SectionCard>
  );
}

/** Active outages on İş listem; nothing renders while none is active. */
export function ActiveOutagesSection() {
  const { t } = useTranslation('services');
  const outages = useOutages(ACTIVE_STATUS);
  if (outages.data === undefined || outages.data.length === 0) {
    return null;
  }

  return (
    <SectionCard title={t('outages.workspace.title')}>
      <List hasDividers density="compact" aria-label={t('outages.workspace.title')}>
        {outages.data.map((item) => (
          <OutageRow key={item.id} item={item} />
        ))}
      </List>
    </SectionCard>
  );
}
