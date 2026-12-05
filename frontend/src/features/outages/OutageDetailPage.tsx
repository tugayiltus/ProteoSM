/**
 * @input The outage id from the route.
 * @output The outage: service, coordinator, location, times, internal note and public text; linked incidents,
 *   update entries and the actions (edit, add update, end, prepare the announcement).
 * @position `/outages/:id`, inside the app shell (IT staff and admins; employees get "not found").
 */
import { Button } from '@astryxdesign/core/Button';
import { Grid, GridSpan } from '@astryxdesign/core/Grid';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { VStack } from '@astryxdesign/core/VStack';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useLocation, useParams } from 'react-router';

import { describeError } from '../../shared/api/errorMessage';
import { ActionDialog } from '../../shared/feedback/ActionDialog';
import { ConfirmDialog } from '../../shared/feedback/ConfirmDialog';
import { FormAlert } from '../../shared/feedback/FormAlert';
import { LoadingState } from '../../shared/feedback/States';
import { formatDateTime } from '../../shared/lib/format';
import { useIsPhone } from '../../shared/list/useIsPhone';
import { useBreadcrumbLabel } from '../../shared/navigation/breadcrumbLabels';
import { PageHeader } from '../../shared/navigation/PageHeader';
import { linkState, useReturnTo } from '../../shared/navigation/returnTo';
import { ROUTE_META } from '../../shared/navigation/routeMeta';
import { StateLink } from '../../shared/navigation/StateLink';
import { RecordLoadError } from '../../shared/page/RecordLoadError';
import { SectionCard } from '../../shared/page/SectionCard';
import { announcementDraftPath, ROUTES, servicePath, ticketPath } from '../../shared/routes';
import { Icons } from '../../shared/ui/icons';
import { useSession } from '../auth/session';
import { Field } from '../changes/Field';
import { TicketStatusBadge } from '../tickets/TicketBadges';

import { ACTIVE_STATUS, useAddOutageUpdate, useEndOutage, useLinkOutageTicket, useOutage, useUnlinkOutageTicket, type OutageDetail } from './api';
import { OutageFormDialog } from './OutageFormDialog';
import { OutageStatusToken } from './OutageStatusToken';

/** Wide screens: content takes two of three columns, the side column one. */
const WIDE_COLUMNS = 3;
const MAIN_SPAN = 2;
const META_SEPARATOR = ' · ';
const ADMIN_ROLE = 'admin';

type Dialog = 'edit' | 'update' | 'end' | 'link' | null;

function UpdateDialog({ outage, onClose }: { outage: OutageDetail; onClose: () => void }) {
  const { t } = useTranslation('services');
  const add = useAddOutageUpdate(outage.id);
  const [text, setText] = useState('');
  return (
    <ActionDialog
      title={t('outages.actions.addUpdate')}
      confirmLabel={t('outages.updates.submit')}
      isPending={add.isPending}
      isConfirmDisabled={text.trim() === ''}
      error={add.error}
      onConfirm={() => add.mutate(text.trim(), { onSuccess: onClose })}
      onClose={onClose}
    >
      <TextArea label={t('outages.updates.text')} value={text} onChange={setText} />
    </ActionDialog>
  );
}

function LinkDialog({ outage, onClose }: { outage: OutageDetail; onClose: () => void }) {
  const { t } = useTranslation('services');
  const link = useLinkOutageTicket(outage.id);
  const [number, setNumber] = useState('');
  return (
    <ActionDialog
      title={t('outages.tickets.link')}
      confirmLabel={t('outages.tickets.confirmLink')}
      isPending={link.isPending}
      isConfirmDisabled={number.trim() === ''}
      error={link.error}
      onConfirm={() => link.mutate(number.trim(), { onSuccess: onClose })}
      onClose={onClose}
    >
      <TextInput label={t('outages.tickets.number')} value={number} onChange={setNumber} />
    </ActionDialog>
  );
}

function EndDialog({ outage, onClose }: { outage: OutageDetail; onClose: () => void }) {
  const { t } = useTranslation('services');
  const me = useSession();
  const [openedVersion] = useState(outage.version);
  const end = useEndOutage(outage.id, openedVersion);
  return (
    <ConfirmDialog
      title={t('outages.actions.end')}
      message={t('outages.end.message')}
      details={me.role === ADMIN_ROLE ? <Text type="supporting">{t('outages.end.announcementReminder')}</Text> : undefined}
      confirmLabel={t('outages.end.confirm')}
      variant="danger"
      isPending={end.isPending}
      error={end.error}
      onConfirm={() => end.mutate(undefined, { onSuccess: onClose })}
      onCancel={onClose}
    />
  );
}

function LinkedTickets({ outage, isActive, onLink }: { outage: OutageDetail; isActive: boolean; onLink: () => void }) {
  const { t } = useTranslation('services');
  const location = useLocation();
  const unlink = useUnlinkOutageTicket(outage.id);
  return (
    <SectionCard
      title={t('outages.tickets.title')}
      emptyMessage={outage.tickets.length === 0 ? t('outages.tickets.none') : undefined}
      actions={isActive && <Button label={t('outages.tickets.link')} variant="secondary" size="sm" icon={<Icon icon={Icons.plus} />} onClick={onLink} />}
    >
      <VStack gap={3}>
        <FormAlert message={unlink.error ? describeError(unlink.error) : null} />
        {outage.tickets.length > 0 && (
          <List hasDividers density="compact" aria-label={t('outages.tickets.title')}>
            {outage.tickets.map((item) => {
              const label = `${item.number}${META_SEPARATOR}${item.subject}`;
              return (
                <ListItem
                  key={item.number}
                  label={
                    item.canOpen ? (
                      <StateLink href={ticketPath(item.number)} state={linkState(location)}>
                        {label}
                      </StateLink>
                    ) : (
                      <Text type="body">{label}</Text>
                    )
                  }
                  description={item.canOpen ? formatDateTime(item.linkedAt) : t('outages.tickets.noAccess')}
                  endContent={
                    <HStack gap={2} vAlign="center">
                      <TicketStatusBadge status={item.status} />
                      {isActive && item.canOpen && (
                        <Button
                          label={t('outages.tickets.unlink')}
                          variant="ghost"
                          size="sm"
                          isLoading={unlink.isPending && unlink.variables === item.number}
                          onClick={() => unlink.mutate(item.number)}
                        />
                      )}
                    </HStack>
                  }
                />
              );
            })}
          </List>
        )}
      </VStack>
    </SectionCard>
  );
}

function OutageActions({ outage, onOpen }: { outage: OutageDetail; onOpen: (dialog: Dialog) => void }) {
  const { t } = useTranslation('services');
  const me = useSession();
  const isActive = outage.status === ACTIVE_STATUS;
  const canAnnounce = me.role === ADMIN_ROLE && isActive;
  if (!(outage.canWrite && isActive) && !canAnnounce) {
    return null;
  }

  return (
    <SectionCard title={t('outages.actions.title')}>
      <HStack gap={2} wrap="wrap">
        {outage.canWrite && isActive && (
          <>
            <Button label={t('outages.actions.addUpdate')} variant="primary" size="sm" onClick={() => onOpen('update')} />
            <Button label={t('outages.actions.edit')} variant="secondary" size="sm" onClick={() => onOpen('edit')} />
          </>
        )}
        {canAnnounce && (
          <Button
            label={t('outages.actions.announce')}
            variant="secondary"
            size="sm"
            href={announcementDraftPath(t('outages.announcementTitle', { service: outage.serviceName }), outage.publicText ?? '')}
          />
        )}
        {outage.canWrite && isActive && <Button label={t('outages.actions.end')} variant="destructive" size="sm" onClick={() => onOpen('end')} />}
      </HStack>
    </SectionCard>
  );
}

function OutageView({ outage }: { outage: OutageDetail }) {
  const { t } = useTranslation('services');
  const isPhone = useIsPhone();
  const location = useLocation();
  const [dialog, setDialog] = useState<Dialog>(null);
  const close = () => setDialog(null);
  const isActive = outage.status === ACTIVE_STATUS;
  const coordinator = outage.coordinatorIsActive ? outage.coordinatorName : t('outages.detail.coordinatorInactive', { name: outage.coordinatorName });
  const side = (
    <VStack gap={4}>
      <OutageActions outage={outage} onOpen={setDialog} />
      <SectionCard title={t('outages.detail.details')}>
        <MetadataList>
          <MetadataListItem label={t('outages.detail.service')}>
            <StateLink href={servicePath(outage.serviceId)} state={linkState(location)}>
              {outage.serviceName}
            </StateLink>
          </MetadataListItem>
          <Field label={t('outages.detail.coordinator')} value={coordinator} />
          <Field label={t('outages.detail.location')} value={outage.locationName ?? t('outages.allLocations')} />
          <Field label={t('outages.detail.startedAt')} value={formatDateTime(outage.startedAt)} />
          <Field label={t('outages.detail.endedAt')} value={outage.endedAt === null ? null : formatDateTime(outage.endedAt)} />
          <Field label={t('outages.detail.updatedAt')} value={formatDateTime(outage.updatedAt)} />
        </MetadataList>
      </SectionCard>
    </VStack>
  );
  const main = (
    <VStack gap={4}>
      <SectionCard>
        <MetadataList label={{ position: 'top' }}>
          <Field label={t('outages.detail.publicText')} value={outage.publicText ?? t('outages.noText')} />
          <Field label={t('outages.detail.internalNote')} value={outage.internalNote ?? t('outages.noText')} />
        </MetadataList>
      </SectionCard>
      <LinkedTickets outage={outage} isActive={isActive} onLink={() => setDialog('link')} />
      <SectionCard title={t('outages.updates.title')} emptyMessage={outage.updates.length === 0 ? t('outages.updates.none') : undefined}>
        {outage.updates.length > 0 && (
          <List hasDividers density="compact" aria-label={t('outages.updates.title')}>
            {outage.updates.map((entry) => (
              <ListItem
                key={entry.id}
                label={<Text wordBreak="break-word">{entry.text}</Text>}
                description={`${entry.authorName}${META_SEPARATOR}${formatDateTime(entry.createdAt)}`}
              />
            ))}
          </List>
        )}
      </SectionCard>
    </VStack>
  );
  return (
    <VStack gap={4}>
      <HStack gap={2} vAlign="center" wrap="wrap">
        <OutageStatusToken status={outage.status} />
      </HStack>
      {/* Phones show the actions before the long content; wide screens put them in a side column. */}
      {isPhone ? (
        <VStack gap={4}>
          {side}
          {main}
        </VStack>
      ) : (
        <Grid columns={WIDE_COLUMNS} gap={4} align="start">
          <GridSpan columns={MAIN_SPAN}>{main}</GridSpan>
          {side}
        </Grid>
      )}
      {dialog === 'edit' && <OutageFormDialog outage={outage} onSaved={close} onClose={close} />}
      {dialog === 'update' && <UpdateDialog outage={outage} onClose={close} />}
      {dialog === 'link' && <LinkDialog outage={outage} onClose={close} />}
      {dialog === 'end' && <EndDialog outage={outage} onClose={close} />}
    </VStack>
  );
}

/** Keyed by id: switching outages starts with fresh dialogs and errors. */
export function OutageDetailPage() {
  const { id = '' } = useParams();
  return <OutageDetailView key={id} id={id} />;
}

function OutageDetailView({ id }: { id: string }) {
  const { t } = useTranslation('services');
  const outage = useOutage(id);
  const backTo = useReturnTo(ROUTES.workspace);
  useBreadcrumbLabel('outageDetail', outage.data?.serviceName);
  if (outage.isPending) {
    return <LoadingState />;
  }

  if (outage.isError) {
    return <RecordLoadError routeId="outageDetail" error={outage.error} onRetry={() => void outage.refetch()} />;
  }

  return (
    <VStack gap={4}>
      <PageHeader
        icon={ROUTE_META.services.icon}
        titleOverride={outage.data.serviceName}
        actions={<Button label={t('outages.detail.back')} variant="secondary" href={backTo} icon={<Icon icon={Icons.arrowLeft} />} />}
      />
      <OutageView outage={outage.data} />
    </VStack>
  );
}
