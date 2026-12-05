/**
 * @input The message id from the route.
 * @output One inbound message: sender, reason, ticket, the reply text and the full text; "Kayda ekle" and "Reddet"
 *   while it waits for review.
 * @position `/inbound-mail/:id`, inside the app shell. Others than admins and intake staff get "not found" (ADR-0056).
 */
import { Button } from '@astryxdesign/core/Button';
import { Grid, GridSpan } from '@astryxdesign/core/Grid';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { VStack } from '@astryxdesign/core/VStack';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useLocation, useParams } from 'react-router';

import { ActionDialog } from '../../shared/feedback/ActionDialog';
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
import { ROUTES, ticketPath } from '../../shared/routes';
import { Icons } from '../../shared/ui/icons';
import { Field } from '../changes/Field';

import { REVIEW_STATUS, useAttachInboundMessage, useDiscardInboundMessage, useInboundMessage, type InboundMessageDetail, senderText } from './api';
import { InboundStatusToken } from './InboundParts';

/** Wide screens: content takes two of three columns, the side column one. */
const WIDE_COLUMNS = 3;
const MAIN_SPAN = 2;

type Dialog = 'attach' | 'discard' | null;

function AttachDialog({ message, onClose }: { message: InboundMessageDetail; onClose: () => void }) {
  const { t } = useTranslation('tickets');
  const attach = useAttachInboundMessage(message.id, message.version);
  const [number, setNumber] = useState(message.ticketNumber ?? '');
  return (
    <ActionDialog
      title={t('inboundMail.actions.attach')}
      confirmLabel={t('inboundMail.actions.confirmAttach')}
      isPending={attach.isPending}
      isConfirmDisabled={number.trim() === ''}
      error={attach.error}
      onConfirm={() => attach.mutate(number.trim(), { onSuccess: onClose })}
      onClose={onClose}
    >
      <VStack gap={2}>
        <Text type="supporting">{t('inboundMail.actions.attachHint')}</Text>
        <TextInput label={t('inboundMail.actions.ticketNumber')} value={number} onChange={setNumber} />
      </VStack>
    </ActionDialog>
  );
}

function DiscardDialog({ message, onClose }: { message: InboundMessageDetail; onClose: () => void }) {
  const { t } = useTranslation('tickets');
  const discard = useDiscardInboundMessage(message.id, message.version);
  const [note, setNote] = useState('');
  return (
    <ActionDialog
      title={t('inboundMail.actions.discard')}
      confirmLabel={t('inboundMail.actions.confirmDiscard')}
      isPending={discard.isPending}
      isConfirmDisabled={note.trim() === ''}
      error={discard.error}
      onConfirm={() => discard.mutate(note.trim(), { onSuccess: onClose })}
      onClose={onClose}
    >
      <TextArea label={t('inboundMail.actions.discardNote')} value={note} onChange={setNote} />
    </ActionDialog>
  );
}

function MessageView({ message }: { message: InboundMessageDetail }) {
  const { t } = useTranslation('tickets');
  const isPhone = useIsPhone();
  const location = useLocation();
  const [dialog, setDialog] = useState<Dialog>(null);
  const close = () => setDialog(null);
  const waits = message.status === REVIEW_STATUS;
  const side = (
    <VStack gap={4}>
      {waits && (
        <SectionCard title={t('inboundMail.actions.title')}>
          <HStack gap={2} wrap="wrap">
            <Button label={t('inboundMail.actions.attach')} variant="primary" size="sm" onClick={() => setDialog('attach')} />
            <Button label={t('inboundMail.actions.discard')} variant="secondary" size="sm" onClick={() => setDialog('discard')} />
          </HStack>
        </SectionCard>
      )}
      <SectionCard title={t('inboundMail.detail.details')}>
        <MetadataList>
          <Field label={t('inboundMail.detail.from')} value={senderText(message)} />
          <Field label={t('inboundMail.detail.senderUser')} value={message.senderName} />
          <Field label={t('inboundMail.detail.receivedAt')} value={formatDateTime(message.receivedAt)} />
          <Field label={t('inboundMail.detail.reason')} value={message.reason === null ? null : t(`inboundMail.reasons.${message.reason}`)} />
          {message.ticketNumber === null ? (
            <Field label={t('inboundMail.detail.ticket')} value={null} />
          ) : (
            <MetadataListItem label={t('inboundMail.detail.ticket')}>
              <StateLink href={ticketPath(message.ticketNumber)} state={linkState(location)}>
                {message.ticketNumber}
              </StateLink>
            </MetadataListItem>
          )}
          {message.attachmentCount > 0 && <Field label={t('inboundMail.detail.attachments')} value={t('inboundMail.attachments', { count: message.attachmentCount })} />}
          {message.handledByName !== null && <Field label={t('inboundMail.detail.handledBy')} value={message.handledByName} />}
          {message.handledAt !== null && <Field label={t('inboundMail.detail.handledAt')} value={formatDateTime(message.handledAt)} />}
          {message.discardNote !== null && <Field label={t('inboundMail.detail.discardNote')} value={message.discardNote} />}
        </MetadataList>
      </SectionCard>
    </VStack>
  );
  const main = (
    <SectionCard>
      <MetadataList label={{ position: 'top' }}>
        <Field label={t('inboundMail.detail.body')} value={message.body ?? t('inboundMail.detail.noBody')} />
        {message.originalText !== null && message.originalText !== message.body && (
          <Field label={t('inboundMail.detail.originalText')} value={message.originalText} />
        )}
      </MetadataList>
    </SectionCard>
  );
  return (
    <VStack gap={4}>
      <HStack gap={2} vAlign="center" wrap="wrap">
        <InboundStatusToken status={message.status} />
      </HStack>
      {/* Phones show the actions before the long text; wide screens put them in a side column. */}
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
      {dialog === 'attach' && <AttachDialog message={message} onClose={close} />}
      {dialog === 'discard' && <DiscardDialog message={message} onClose={close} />}
    </VStack>
  );
}

/** Keyed by id: switching messages starts with fresh dialogs and errors. */
export function InboundMessagePage() {
  const { id = '' } = useParams();
  return <InboundMessageView key={id} id={id} />;
}

function InboundMessageView({ id }: { id: string }) {
  const { t } = useTranslation('tickets');
  const message = useInboundMessage(id);
  const backTo = useReturnTo(ROUTES.inboundMail);
  const title = message.data ? message.data.subject || t('inboundMail.noSubject') : undefined;
  useBreadcrumbLabel('inboundMessage', title);
  if (message.isPending) {
    return <LoadingState />;
  }

  if (message.isError) {
    return <RecordLoadError routeId="inboundMessage" error={message.error} onRetry={() => void message.refetch()} />;
  }

  return (
    <VStack gap={4}>
      <PageHeader
        icon={ROUTE_META.inboundMail.icon}
        titleOverride={title}
        actions={<Button label={t('inboundMail.detail.back')} variant="secondary" href={backTo} icon={<Icon icon={Icons.arrowLeft} />} />}
      />
      <MessageView message={message.data} />
    </VStack>
  );
}
