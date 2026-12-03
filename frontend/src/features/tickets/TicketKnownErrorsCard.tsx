/**
 * @input An incident, whether the viewer is IT staff or an admin, and a callback that adds text to the public reply.
 * @output The "Bilinen hatalar" card: known errors of the incident's service with "Probleme bağla" and "Yanıta ekle".
 * @position Ticket detail page, main column, under the problem card. Employees and requests get no card and make no request.
 */
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { List, ListItem } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { VStack } from '@astryxdesign/core/VStack';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';

import { describeError } from '../../shared/api/errorMessage';
import { FormAlert } from '../../shared/feedback/FormAlert';
import { ErrorState } from '../../shared/feedback/States';
import { linkState } from '../../shared/navigation/returnTo';
import { StateLink } from '../../shared/navigation/StateLink';
import { SectionCard } from '../../shared/page/SectionCard';
import { articlePath, problemPath, ROUTES, SERVICE_FILTER_PARAM } from '../../shared/routes';
import { useLinkIncidentToProblem, useTicketKnownErrors, useTicketProblem, type KnownErrorSuggestion } from '../problems/api';
import { ImpactBadge } from '../problems/ProblemBadges';

import type { TicketDetail } from './api';

const META_SEPARATOR = ' · ';
const INCIDENT_KIND: TicketDetail['kind'] = 'incident';
const KNOWN_ERROR_STATUS = 'known_error';
const STATUS_PARAM = 'status';

const knownErrorsListPath = (serviceId: string) =>
  `${ROUTES.problems}?${new URLSearchParams({ [SERVICE_FILTER_PARAM]: serviceId, [STATUS_PARAM]: KNOWN_ERROR_STATUS }).toString()}`;

interface RowProps {
  item: KnownErrorSuggestion;
  /** The incident's problem number, null when it has none, undefined while it loads. */
  linkedNumber: string | null | undefined;
  isLinking: boolean;
  onLink: (number: string) => void;
  onInsertReply: (text: string) => void;
}

/**
 * Only a published, employee-visible article goes into the reply. The workaround field is internal and is never copied
 * (ADR-0019); the server refuses an internal article in a public reply too.
 */
function KnownErrorRow({ item, linkedNumber, isLinking, onLink, onInsertReply }: RowProps) {
  const { t } = useTranslation('tickets');
  const location = useLocation();
  const isLinked = linkedNumber === item.number;
  const articleId = item.articleIsPublic ? item.articleId : null;
  return (
    <ListItem
      label={
        <StateLink href={problemPath(item.number)} state={linkState(location)}>
          {`${item.number}${META_SEPARATOR}${item.title}`}
        </StateLink>
      }
      description={
        <VStack gap={2}>
          <Text type="supporting" maxLines={2} wordBreak="break-word">
            {`${t('problem.workaround')}: ${item.workaround ?? t('problem.noWorkaround')}`}
          </Text>
          <HStack gap={2} wrap="wrap" vAlign="center">
            <ImpactBadge impact={item.impact} />
            {isLinked && <Token size="sm" color="blue" label={t('knownErrors.linked')} />}
            {linkedNumber === null && (
              <Button label={t('problem.link')} variant="secondary" size="sm" isLoading={isLinking} onClick={() => onLink(item.number)} />
            )}
            <Button
              label={t('knownErrors.insert')}
              variant="secondary"
              size="sm"
              isDisabled={articleId == null}
              tooltip={articleId == null ? t('knownErrors.noPublicArticle') : undefined}
              onClick={() => articleId != null && onInsertReply(`${item.articleTitle ?? item.title}: ${articlePath(articleId)}`)}
            />
          </HStack>
        </VStack>
      }
    />
  );
}

/** Known errors of the same service; the match is by service only (ADR-0052). */
export function TicketKnownErrorsCard({ ticket, isStaff, onInsertReply }: { ticket: TicketDetail; isStaff: boolean; onInsertReply: (text: string) => void }) {
  const { t } = useTranslation('tickets');
  const location = useLocation();
  const shown = isStaff && ticket.kind === INCIDENT_KIND;
  const serviceId = shown ? ticket.service?.id : undefined;
  const knownErrors = useTicketKnownErrors(ticket.number, serviceId);
  const problem = useTicketProblem(ticket.number, shown);
  const link = useLinkIncidentToProblem(ticket.number);
  if (!shown) {
    return null;
  }

  if (serviceId === undefined) {
    return <SectionCard title={t('knownErrors.title')} emptyMessage={t('knownErrors.noService')} />;
  }

  const data = knownErrors.data;
  if (data !== undefined && data.total === 0) {
    return <SectionCard title={t('knownErrors.title')} emptyMessage={t('knownErrors.none')} />;
  }

  return (
    <SectionCard
      title={t('knownErrors.title')}
      actions={
        data !== undefined &&
        data.total > data.items.length && (
          <StateLink href={knownErrorsListPath(serviceId)} state={linkState(location)}>
            {t('knownErrors.showAll', { count: data.total })}
          </StateLink>
        )
      }
    >
      <VStack gap={3}>
        {knownErrors.isError && <ErrorState error={knownErrors.error} onRetry={() => void knownErrors.refetch()} />}
        <FormAlert message={link.error ? describeError(link.error) : null} />
        {data !== undefined && (
          <List density="compact" aria-label={t('knownErrors.title')}>
            {data.items.map((item) => (
              <KnownErrorRow
                key={item.number}
                item={item}
                linkedNumber={problem.data === undefined ? undefined : (problem.data?.number ?? null)}
                isLinking={link.isPending && link.variables === item.number}
                onLink={(number) => link.mutate(number)}
                onInsertReply={onInsertReply}
              />
            ))}
          </List>
        )}
      </VStack>
    </SectionCard>
  );
}
