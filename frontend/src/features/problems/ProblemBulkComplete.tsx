/**
 * @input A problem and its linked incidents.
 * @output The "Bağlı arızaları tamamla" button, a preview dialog with one shared public resolution, and a result dialog.
 * @position Problem detail page, actions of the İlgili arızalar panel. Only a resolved problem with open incidents shows it.
 */
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { List, ListItem } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';

import { translateErrorCode } from '../../shared/api/errorMessage';
import { ActionDialog } from '../../shared/feedback/ActionDialog';
import { InfoDialog } from '../../shared/feedback/InfoDialog';
import { ErrorState, LoadingState } from '../../shared/feedback/States';
import { linkState } from '../../shared/navigation/returnTo';
import { StateLink } from '../../shared/navigation/StateLink';
import { ticketPath } from '../../shared/routes';
import { TicketStatusBadge } from '../tickets/TicketBadges';

import {
  useBulkComplete,
  useBulkCompletePreview,
  useProblemTickets,
  type BulkCompleteCandidate,
  type BulkCompleteResult,
  type ProblemDetail,
} from './api';

const META_SEPARATOR = ' · ';
const RESOLVED_STATUS: ProblemDetail['status'] = 'resolved';
const CLOSED_TICKET_STATUSES: readonly string[] = ['completed', 'cancelled'];
const KNOWN_REASONS = ['already_closed', 'on_hold', 'no_access', 'changed', 'not_linked'] as const;
type KnownReason = (typeof KNOWN_REASONS)[number];

const isKnownReason = (reason: string): reason is KnownReason => (KNOWN_REASONS as readonly string[]).includes(reason);

/** A skip reason is a bulk reason code or, from the single completion rules, an API error code. */
function useReasonText() {
  const { t } = useTranslation('problems');
  return (reason: string): string => (isKnownReason(reason) ? t(`bulk.reason.${reason}`) : translateErrorCode(reason));
}

function CandidateRow({ item, isChecked, onToggle }: { item: BulkCompleteCandidate; isChecked: boolean; onToggle: (checked: boolean) => void }) {
  const { t } = useTranslation('problems');
  const reasonText = useReasonText();
  const label = `${item.number}${META_SEPARATOR}${item.subject}`;
  const notes: string[] = [];
  if (item.requesterName != null) {
    notes.push(item.requesterName);
  }
  if (item.reason != null) {
    notes.push(reasonText(item.reason));
  } else if (item.openTaskCount != null && item.openTaskCount > 0) {
    notes.push(t('bulk.openTasks', { count: item.openTaskCount }));
  }

  return (
    <ListItem
      label={
        item.isEligible ? (
          <CheckboxInput label={label} value={isChecked} onChange={onToggle} />
        ) : (
          <Text type="body">{label}</Text>
        )
      }
      description={notes.join(META_SEPARATOR)}
      endContent={<TicketStatusBadge status={item.status} />}
    />
  );
}

function PreviewDialog({ problem, onDone, onClose }: { problem: ProblemDetail; onDone: (result: BulkCompleteResult) => void; onClose: () => void }) {
  const { t } = useTranslation('problems');
  const preview = useBulkCompletePreview(problem.number);
  const complete = useBulkComplete(problem.number);
  const [resolution, setResolution] = useState<string | null>(null);
  const [unchecked, setUnchecked] = useState<ReadonlySet<string>>(new Set());
  const data = preview.data;
  const eligible = data?.tickets.flatMap((c) => (c.isEligible && c.version != null ? [{ number: c.number, version: c.version }] : [])) ?? [];
  const chosen = eligible.filter((c) => !unchecked.has(c.number));
  const text = resolution ?? data?.resolution ?? '';
  const max = data?.maxTickets ?? 0;
  const toggle = (number: string, checked: boolean) =>
    setUnchecked((current) => {
      const next = new Set(current);
      if (checked) {
        next.delete(number);
      } else {
        next.add(number);
      }
      return next;
    });

  return (
    <ActionDialog
      title={t('bulk.title')}
      confirmLabel={t('bulk.confirm', { count: chosen.length })}
      isPending={complete.isPending}
      isConfirmDisabled={chosen.length === 0 || chosen.length > max || text.trim() === ''}
      error={complete.error}
      onConfirm={() =>
        complete.mutate({ resolution: text.trim(), tickets: chosen }, { onSuccess: onDone })
      }
      onClose={onClose}
    >
      {preview.isPending && <LoadingState />}
      {preview.isError && <ErrorState error={preview.error} onRetry={() => void preview.refetch()} />}
      {data !== undefined && (
        <>
          <Banner status="warning" title={t('bulk.publicWarning')} />
          <TextArea label={t('bulk.resolution')} value={text} onChange={setResolution} />
          {chosen.length > max && <Banner status="error" title={t('bulk.limit', { max })} />}
          {eligible.length === 0 && <Text type="supporting">{t('bulk.none')}</Text>}
          <List hasDividers density="compact" aria-label={t('links.incidents')}>
            {data.tickets.map((item) => (
              <CandidateRow key={item.number} item={item} isChecked={!unchecked.has(item.number)} onToggle={(checked) => toggle(item.number, checked)} />
            ))}
          </List>
        </>
      )}
    </ActionDialog>
  );
}

function ResultDialog({ result, onClose }: { result: BulkCompleteResult; onClose: () => void }) {
  const { t } = useTranslation('problems');
  const reasonText = useReasonText();
  const location = useLocation();
  const skipped = result.tickets.filter((r) => !r.isCompleted);
  return (
    <InfoDialog title={t('bulk.resultTitle')} message={t('bulk.result', { completed: result.completedCount, skipped: result.skippedCount })} onClose={onClose}>
      {skipped.length > 0 && (
        <List hasDividers density="compact" aria-label={t('bulk.resultTitle')}>
          {skipped.map((row) => (
            <ListItem key={row.number} label={
                <StateLink href={ticketPath(row.number)} state={linkState(location)}>
                  {row.number}
                </StateLink>
              } description={row.reason == null ? null : reasonText(row.reason)} />
          ))}
        </List>
      )}
    </InfoDialog>
  );
}

/** Owner-team members and admins of a resolved problem complete its open incidents in one step (ADR-0053). */
export function ProblemBulkComplete({ problem }: { problem: ProblemDetail }) {
  const { t } = useTranslation('problems');
  const tickets = useProblemTickets(problem.number);
  const [isOpen, setIsOpen] = useState(false);
  const [result, setResult] = useState<BulkCompleteResult | null>(null);
  const hasOpenIncident = tickets.data?.some((item) => !CLOSED_TICKET_STATUSES.includes(item.status)) ?? false;
  const shown = problem.canWork && problem.status === RESOLVED_STATUS && hasOpenIncident;
  return (
    <>
      {shown && <Button label={t('bulk.open')} variant="secondary" size="sm" onClick={() => setIsOpen(true)} />}
      {isOpen && (
        <PreviewDialog
          problem={problem}
          onDone={(done) => {
            setIsOpen(false);
            setResult(done);
          }}
          onClose={() => setIsOpen(false)}
        />
      )}
      {result !== null && <ResultDialog result={result} onClose={() => setResult(null)} />}
    </>
  );
}
