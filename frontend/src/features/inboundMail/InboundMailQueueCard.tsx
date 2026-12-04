/**
 * @input Nothing.
 * @output A card link to the inbound mail review queue (Gelen e-postalar), with the count of messages that wait for review.
 * @position IT workspace (İş listem), beside the ticket, task, change and problem queue cards.
 */
import { useTranslation } from 'react-i18next';

import { ApiError } from '../../shared/api/errors';
import { ActionCard } from '../../shared/page/ActionCard';
import { ROUTES } from '../../shared/routes';

import { REVIEW_STATUS, useInboundMessages } from './api';

const COUNT_PAGE_SIZE = 1;
const FIRST_PAGE = 1;
const PENDING_COUNT = '…';
const HTTP_NOT_FOUND = 404;

/** Shows nothing for staff outside the intake team: the server answers 404 to them. */
export function InboundMailQueueCard() {
  const { t } = useTranslation('tickets');
  const count = useInboundMessages(REVIEW_STATUS, FIRST_PAGE, COUNT_PAGE_SIZE);
  if (count.error instanceof ApiError && count.error.status === HTTP_NOT_FOUND) {
    return null;
  }
  const title = t('inboundMail.listCaption');
  const countText = count.data ? t('inboundMail.cardCount', { count: count.data.totalCount }) : PENDING_COUNT;
  return <ActionCard to={ROUTES.inboundMail} title={title} description={countText} label={`${title} ${countText}`} icon="inbox" iconColor="accent" />;
}
