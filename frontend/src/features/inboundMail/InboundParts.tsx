/**
 * @input An inbound message status or review reason.
 * @output Small shared pieces of the inbound mail pages: the status token and the reason text.
 * @position Used by the review queue list and the message page.
 */
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import type { ComponentProps } from 'react';
import { useTranslation } from 'react-i18next';

import type { InboundMessageStatus, InboundReviewReason, ListedStatus } from './api';

const STATUS_COLOR: Record<ListedStatus, ComponentProps<typeof Token>['color']> = {
  review: 'orange',
  applied: 'green',
  attached: 'blue',
  discarded: 'gray',
};

const isListed = (status: InboundMessageStatus): status is ListedStatus => status in STATUS_COLOR;

export function InboundStatusToken({ status }: { status: InboundMessageStatus }) {
  const { t } = useTranslation('tickets');
  return isListed(status) ? <Token label={t(`inboundMail.statuses.${status}`)} color={STATUS_COLOR[status]} size="sm" /> : null;
}

export function ReasonText({ reason }: { reason: InboundReviewReason | null }) {
  const { t } = useTranslation('tickets');
  return reason === null ? null : <Text type="supporting">{t(`inboundMail.reasons.${reason}`)}</Text>;
}
