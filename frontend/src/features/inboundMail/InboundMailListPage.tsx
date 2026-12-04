/**
 * @input Nothing; status and page come from the URL query.
 * @output The inbound mail review queue: sender, subject, reason, ticket and time, each row opens the message.
 * @position `/inbound-mail`, inside the app shell. Admins and IT staff of the intake team; others see a notice (ADR-0056).
 */
import { Banner } from '@astryxdesign/core/Banner';
import { Card } from '@astryxdesign/core/Card';
import { HStack } from '@astryxdesign/core/HStack';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Selector } from '@astryxdesign/core/Selector';
import { StackItem } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';

import { ApiError } from '../../shared/api/errors';
import { ListStatus } from '../../shared/feedback/ListStatus';
import { formatDateTime } from '../../shared/lib/format';
import { DataList, type DataColumn } from '../../shared/list/DataList';
import { ListToolbar } from '../../shared/list/ListToolbar';
import { useListParams } from '../../shared/list/useListParams';
import { PageHeader } from '../../shared/navigation/PageHeader';
import { linkState } from '../../shared/navigation/returnTo';
import { ROUTE_META } from '../../shared/navigation/routeMeta';
import { StateLink } from '../../shared/navigation/StateLink';
import { inboundMessagePath } from '../../shared/routes';

import { LISTED_STATUSES, REVIEW_STATUS, useInboundMessages, type InboundMessageItem, type ListedStatus, senderText } from './api';
import { InboundStatusToken, ReasonText } from './InboundParts';

const PAGE_SIZE = 20;
const SKELETON_ROWS = 5;
const STATUS_FILTER_KEY = 'status';
const FILTER_KEYS = [STATUS_FILTER_KEY] as const;
const HTTP_NOT_FOUND = 404;

/** An empty or unknown status shows the messages that wait for review. */
const readStatus = (value: string): ListedStatus => LISTED_STATUSES.find((status) => status === value) ?? REVIEW_STATUS;

export function InboundMailListPage() {
  const { t } = useTranslation('tickets');
  const location = useLocation();
  const list = useListParams(FILTER_KEYS);
  const status = readStatus(list.filters.status);
  const messages = useInboundMessages(status, list.page, PAGE_SIZE);
  // The server answers "not found" to staff outside the intake team, so the queue does not exist for them.
  const hasNoAccess = messages.error instanceof ApiError && messages.error.status === HTTP_NOT_FOUND;

  const subjectLink = (message: InboundMessageItem) => (
    <StateLink href={inboundMessagePath(message.id)} state={linkState(location)}>
      {message.subject === '' ? t('inboundMail.noSubject') : message.subject}
    </StateLink>
  );

  const columns: DataColumn<InboundMessageItem>[] = [
    {
      key: 'from',
      header: t('inboundMail.columns.from'),
      renderCell: (message) => (
        <Text type="body" wordBreak="break-all">
          {senderText(message)}
        </Text>
      ),
    },
    { key: 'subject', header: t('inboundMail.columns.subject'), renderCell: subjectLink },
    { key: 'reason', header: t('inboundMail.columns.reason'), renderCell: (message) => <ReasonText reason={message.reason} /> },
    { key: 'ticket', header: t('inboundMail.columns.ticket'), renderCell: (message) => message.ticketNumber ?? '' },
    { key: 'status', header: t('inboundMail.columns.status'), renderCell: (message) => <InboundStatusToken status={message.status} /> },
    { key: 'receivedAt', header: t('inboundMail.columns.receivedAt'), renderCell: (message) => formatDateTime(message.receivedAt) },
  ];

  const renderCard = (message: InboundMessageItem) => (
    <VStack gap={2}>
      <HStack gap={2} hAlign="between" vAlign="start">
        <StackItem size="fill">{subjectLink(message)}</StackItem>
        <StackItem>
          <InboundStatusToken status={message.status} />
        </StackItem>
      </HStack>
      <VStack gap={0}>
        <Text type="body" wordBreak="break-all">
          {senderText(message)}
        </Text>
        <ReasonText reason={message.reason} />
        <Text type="supporting">{formatDateTime(message.receivedAt)}</Text>
      </VStack>
    </VStack>
  );

  return (
    <VStack gap={4}>
      <PageHeader icon={ROUTE_META.inboundMail.icon} description={t('inboundMail.intro')} />
      {hasNoAccess ? (
        <Banner status="info" title={t('inboundMail.noAccess')} />
      ) : (
        <>
          <ListToolbar
            title={t('inboundMail.listCaption')}
            activeCount={list.activeCount}
            onClear={list.clear}
            filters={
              <Selector
                label={t('inboundMail.filters.status')}
                value={status}
                options={LISTED_STATUSES.map((value) => ({ value, label: t(`inboundMail.statuses.${value}`) }))}
                onChange={(value) => list.setFilter(STATUS_FILTER_KEY, value === REVIEW_STATUS ? '' : value)}
              />
            }
          />
          <Card padding={0}>
            <ListStatus
              isPending={messages.isPending}
              isError={messages.isError}
              error={messages.error}
              count={messages.data?.items.length}
              activeCount={list.activeCount}
              onClear={list.clear}
              onRetry={() => void messages.refetch()}
              firstUseMessage={t('inboundMail.firstUse')}
              rows={SKELETON_ROWS}
            />
            {messages.data && messages.data.items.length > 0 && (
              <DataList items={messages.data.items} columns={columns} getKey={(message) => message.id} renderCard={renderCard} caption={t('inboundMail.listCaption')} />
            )}
          </Card>
          {messages.data && messages.data.items.length > 0 && (
            <Pagination page={messages.data.page} pageSize={messages.data.pageSize} totalItems={messages.data.totalCount} onChange={list.setPage} />
          )}
        </>
      )}
    </VStack>
  );
}
