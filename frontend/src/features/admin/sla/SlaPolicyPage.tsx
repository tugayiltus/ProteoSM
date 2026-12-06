/**
 * @input Nothing; the current SLA policy version comes from the API.
 * @output Target minutes and warning percents per kind, priority and metric, service targets, pause rules, and "save as new version".
 * @position `/admin/sla/policy`, inside the admin shell.
 */
import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { HStack } from '@astryxdesign/core/HStack';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Text } from '@astryxdesign/core/Text';
import { useToast } from '@astryxdesign/core/Toast';
import { VStack } from '@astryxdesign/core/VStack';
import { useEffect, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';

import { describeError } from '../../../shared/api/errorMessage';
import { FormAlert } from '../../../shared/feedback/FormAlert';
import { ErrorState, LoadingState } from '../../../shared/feedback/States';
import { UnsavedChangesGuard } from '../../../shared/feedback/UnsavedChangesGuard';
import { DataList, type DataColumn } from '../../../shared/list/DataList';
import { PageHeader } from '../../../shared/navigation/PageHeader';
import { ROUTE_META } from '../../../shared/navigation/routeMeta';
import { SectionCard } from '../../../shared/page/SectionCard';
import { useFormatBusinessDuration } from '../../tickets/slaState';

import {
  SLA_HOLD_REASONS,
  SLA_KINDS,
  SLA_METRICS,
  SLA_PRIORITIES,
  useCreateSlaPolicyVersion,
  useProblemTargets,
  useSlaPolicy,
  useUpdateProblemTargets,
  type ProblemTargetsDto,
  type ProblemTargetDto,
  type HoldReason,
  type PauseRuleItem,
  type PolicyDetail,
  type PolicyTargetItem,
  type Priority,
  type SlaMetric,
  type TicketKind,
} from './api';
import { cellKey, diffPauses, diffTargets, type CellDraft, type PauseDraft } from './policyChanges';
import { PolicyChangeSummary } from './PolicyChangeSummary';
import { toServiceDrafts, type ServiceTargetDraft } from './serviceDrafts';
import { ServiceTargetsSection } from './ServiceTargetsSection';

const MIN_WARNING_PERCENT = 1;
const MAX_WARNING_PERCENT = 99;
const MIN_TARGET_MINUTES = 1;
const MAX_TARGET_MINUTES = 366 * 24 * 60;
const INPUT_WIDTH = 120;
const SECONDS_PER_MINUTE = 60;
const SKELETON_ROWS = 8;
const PROBLEM_SKELETON_ROWS = 3;
const PROBLEM_IMPACTS: readonly ProblemTargetDto['impact'][] = ['high', 'medium', 'low'];

interface TargetRow {
  kind: TicketKind;
  priority: Priority;
}

const TARGET_ROWS: readonly TargetRow[] = SLA_KINDS.flatMap((kind) => SLA_PRIORITIES.map((priority) => ({ kind, priority })));

const isBaseTarget = (target: PolicyTargetItem) => target.requestTypeId === null && target.serviceId == null;
const isRequestTypeTarget = (target: PolicyTargetItem) => target.requestTypeId !== null;

function inRange(value: number | null, min: number, max: number): number | null {
  return value !== null && Number.isInteger(value) && value >= min && value <= max ? value : null;
}

/** A business-minute value as hours and minutes next to the raw number, so a long target stays readable. */
function DurationHint({ minutes }: { minutes: number | null }) {
  const { t } = useTranslation('admin');
  const formatDuration = useFormatBusinessDuration();
  if (inRange(minutes, MIN_TARGET_MINUTES, MAX_TARGET_MINUTES) === null || minutes === null) {
    return null;
  }
  return <Text type="supporting">{t('slaPolicy.readable', { duration: formatDuration(minutes * SECONDS_PER_MINUTE) })}</Text>;
}

/**
 * Service rows as API targets, or null when a row is incomplete or repeats a service, kind and priority. Each row takes
 * the warning percent of the default target it overrides.
 */
function toServiceTargets(rows: readonly ServiceTargetDraft[], defaults: readonly PolicyTargetItem[]): PolicyTargetItem[] | null {
  const seen = new Set<string>();
  const targets: PolicyTargetItem[] = [];
  for (const row of rows) {
    const key = `${row.serviceId}-${row.kind}-${row.priority}`;
    if (row.serviceId === null || seen.has(key)) {
      return null;
    }
    seen.add(key);
    for (const metric of SLA_METRICS) {
      const targetMinutes = inRange(metric === 'first_response' ? row.firstResponse : row.resolution, MIN_TARGET_MINUTES, MAX_TARGET_MINUTES);
      const warning = defaults.find((x) => x.kind === row.kind && x.priority === row.priority && x.metric === metric)?.warningPercent;
      if (targetMinutes === null || warning === undefined) {
        return null;
      }
      targets.push({ kind: row.kind, priority: row.priority, requestTypeId: null, serviceId: row.serviceId, metric, targetMinutes, warningPercent: warning, alwaysOpen: row.alwaysOpen });
    }
  }
  return targets;
}

/** Each form reports whether it holds unsaved edits; the page keeps one leave guard, since a router allows one blocker. */
type DirtyReport = (isDirty: boolean) => void;

function PolicyForm({ policy, onDirtyChange }: { policy: PolicyDetail; onDirtyChange: DirtyReport }) {
  const { t } = useTranslation('admin');
  const { t: tt } = useTranslation('tickets');
  const showToast = useToast();
  const create = useCreateSlaPolicyVersion();
  const [cells, setCells] = useState<Record<string, CellDraft>>(() =>
    Object.fromEntries(policy.targets.filter(isBaseTarget).map((x) => [cellKey(x.kind, x.priority, x.metric), { minutes: x.targetMinutes, percent: x.warningPercent }])),
  );
  const [pauses, setPauses] = useState<PauseDraft>(() => {
    const draft = {} as PauseDraft;
    for (const reason of SLA_HOLD_REASONS) {
      const rule = policy.pauseRules.find((r) => r.holdReason === reason);
      draft[reason] = { firstResponse: rule?.pausesFirstResponse ?? false, resolution: rule?.pausesResolution ?? false };
    }
    return draft;
  });
  const [serviceRows, setServiceRows] = useState<ServiceTargetDraft[]>(() => toServiceDrafts(policy.targets));
  const [invalid, setInvalid] = useState(false);

  const setCell = (key: string, change: Partial<CellDraft>) => {
    setCells((current) => ({ ...current, [key]: { ...(current[key] ?? { minutes: null, percent: null }), ...change } }));
  };
  const setPause = (reason: HoldReason, metric: SlaMetric, value: boolean) => {
    setPauses((current) => ({ ...current, [reason]: { ...current[reason], [metric === 'first_response' ? 'firstResponse' : 'resolution']: value } }));
  };

  const onSubmit = (event: FormEvent) => {
    event.preventDefault();
    const targets: PolicyTargetItem[] = [];
    for (const { kind, priority } of TARGET_ROWS) {
      for (const metric of SLA_METRICS) {
        const cell = cells[cellKey(kind, priority, metric)];
        const targetMinutes = inRange(cell?.minutes ?? null, MIN_TARGET_MINUTES, MAX_TARGET_MINUTES);
        const warningPercent = inRange(cell?.percent ?? null, MIN_WARNING_PERCENT, MAX_WARNING_PERCENT);
        if (targetMinutes === null || warningPercent === null) {
          setInvalid(true);
          return;
        }
        targets.push({ kind, priority, requestTypeId: null, metric, targetMinutes, warningPercent, alwaysOpen: false });
      }
    }
    const serviceTargets = toServiceTargets(serviceRows, targets);
    if (serviceTargets === null) {
      setInvalid(true);
      return;
    }
    setInvalid(false);
    const pauseRules: PauseRuleItem[] = SLA_HOLD_REASONS.filter((r) => pauses[r].firstResponse || pauses[r].resolution).map((holdReason) => ({
      holdReason,
      pausesFirstResponse: pauses[holdReason].firstResponse,
      pausesResolution: pauses[holdReason].resolution,
    }));
    // Request-type overrides are not edited here; they carry over unchanged into the new version.
    const overrides = policy.targets.filter(isRequestTypeTarget);
    create.mutate({ targets: [...targets, ...serviceTargets, ...overrides], pauseRules }, { onSuccess: () => showToast({ body: t('slaPolicy.saved') }) });
  };

  const changes = diffTargets(policy.targets, cells);
  const pauseChanges = diffPauses(policy.pauseRules, pauses);
  const servicesChanged = JSON.stringify(serviceRows) !== JSON.stringify(toServiceDrafts(policy.targets));
  const isDirty = changes.length > 0 || pauseChanges.length > 0 || servicesChanged;
  // Synchronizes the page's leave guard with this draft.
  useEffect(() => onDirtyChange(isDirty), [isDirty, onDirtyChange]);

  const alert = invalid ? t('slaPolicy.invalid') : create.error ? describeError(create.error) : null;
  const rowLabel = ({ kind, priority }: TargetRow) => `${tt(`kinds.${kind}`)} · ${tt(`priorities.${priority}`)}`;

  /** The column header names the inputs on screen; each label keeps the full name for screen readers. */
  const targetInputs = (row: TargetRow, metric: SlaMetric) => {
    const key = cellKey(row.kind, row.priority, metric);
    const label = `${tt(`kinds.${row.kind}`)} ${tt(`priorities.${row.priority}`)} ${tt(`sla.metrics.${metric}`)}`;
    return (
      <VStack gap={1}>
        <HStack gap={2} wrap="wrap">
        <NumberInput
          label={`${label} ${t('slaPolicy.targetMinutes')}`}
          isLabelHidden
          isIntegerOnly
          hasClear
          width={INPUT_WIDTH}
          units={t('slaPolicy.minutesUnit')}
          value={cells[key]?.minutes ?? null}
          onChange={(value: number | null) => setCell(key, { minutes: value })}
        />
        <NumberInput
          label={`${label} ${t('slaPolicy.warningPercent')}`}
          isLabelHidden
          isIntegerOnly
          hasClear
          width={INPUT_WIDTH}
          units={t('slaPolicy.percentUnit')}
          value={cells[key]?.percent ?? null}
          onChange={(value: number | null) => setCell(key, { percent: value })}
        />
        </HStack>
        <DurationHint minutes={cells[key]?.minutes ?? null} />
      </VStack>
    );
  };

  const columns: DataColumn<TargetRow>[] = [
    { key: 'row', header: tt('sla.listColumn'), renderCell: (row) => <Text type="label">{rowLabel(row)}</Text> },
    ...SLA_METRICS.map((metric) => ({ key: metric, header: tt(`sla.metrics.${metric}`), renderCell: (row: TargetRow) => targetInputs(row, metric) })),
  ];
  const renderCard = (row: TargetRow) => (
    <VStack gap={2}>
      <Text type="label">{rowLabel(row)}</Text>
      {SLA_METRICS.map((metric) => (
        <VStack key={metric} gap={1}>
          <Text type="supporting">{tt(`sla.metrics.${metric}`)}</Text>
          {targetInputs(row, metric)}
        </VStack>
      ))}
    </VStack>
  );

  return (
    <form noValidate onSubmit={onSubmit}>
      <VStack gap={4}>
        <FormAlert message={alert} />
        <SectionCard title={t('slaPolicy.targetsTitle')} padding={0}>
          <DataList items={TARGET_ROWS} columns={columns} getKey={(row) => `${row.kind}-${row.priority}`} renderCard={renderCard} caption={t('slaPolicy.targetsTitle')} />
        </SectionCard>
        <ServiceTargetsSection rows={serviceRows} onChange={setServiceRows} />
        <SectionCard title={t('slaPolicy.pauseTitle')}>
          <Text type="supporting">{t('slaPolicy.pauseHint')}</Text>
          <VStack gap={3}>
            {SLA_HOLD_REASONS.map((reason) => (
              <VStack key={reason} gap={1}>
                <Text type="label">{tt(`holdReasons.${reason}`)}</Text>
                <HStack gap={4} wrap="wrap">
                  {SLA_METRICS.map((metric) => (
                    <CheckboxInput
                      key={metric}
                      label={`${tt(`holdReasons.${reason}`)}: ${metric === 'first_response' ? t('slaPolicy.pausesFirstResponse') : t('slaPolicy.pausesResolution')}`}
                      value={metric === 'first_response' ? pauses[reason].firstResponse : pauses[reason].resolution}
                      onChange={(checked: boolean) => setPause(reason, metric, checked)}
                    />
                  ))}
                </HStack>
              </VStack>
            ))}
          </VStack>
        </SectionCard>
        <PolicyChangeSummary
          changes={changes}
          pauseChanges={pauseChanges}
          servicesChanged={servicesChanged}
        />
        <HStack hAlign="end">
          <Button type="submit" label={t('slaPolicy.save')} variant="primary" isLoading={create.isPending} />
        </HStack>
      </VStack>
    </form>
  );
}

function ProblemTargetsForm({ data, onDirtyChange }: { data: ProblemTargetsDto; onDirtyChange: DirtyReport }) {
  const { t } = useTranslation('admin');
  const { t: tp } = useTranslation('problems');
  const showToast = useToast();
  const update = useUpdateProblemTargets();
  const [saved] = useState<Record<string, CellDraft>>(() =>
    Object.fromEntries(data.targets.map((x) => [x.impact, { minutes: x.targetMinutes, percent: x.warningPercent }])),
  );
  const [cells, setCells] = useState(saved);
  const [invalid, setInvalid] = useState(false);
  const isDirty = JSON.stringify(cells) !== JSON.stringify(saved);
  // Synchronizes the page's leave guard with this draft.
  useEffect(() => onDirtyChange(isDirty), [isDirty, onDirtyChange]);

  const setCell = (impact: string, change: Partial<CellDraft>) =>
    setCells((current) => ({ ...current, [impact]: { ...(current[impact] ?? { minutes: null, percent: null }), ...change } }));

  const onSubmit = (event: FormEvent) => {
    event.preventDefault();
    const targets: ProblemTargetDto[] = [];
    for (const impact of PROBLEM_IMPACTS) {
      const targetMinutes = inRange(cells[impact]?.minutes ?? null, MIN_TARGET_MINUTES, MAX_TARGET_MINUTES);
      const warningPercent = inRange(cells[impact]?.percent ?? null, MIN_WARNING_PERCENT, MAX_WARNING_PERCENT);
      if (targetMinutes === null || warningPercent === null) {
        setInvalid(true);
        return;
      }
      targets.push({ impact, targetMinutes, warningPercent });
    }
    setInvalid(false);
    update.mutate({ targets, version: data.version }, { onSuccess: () => showToast({ body: t('slaPolicy.problem.saved') }) });
  };

  const alert = invalid ? t('slaPolicy.invalid') : update.error ? describeError(update.error) : null;
  return (
    <form noValidate onSubmit={onSubmit}>
      <SectionCard title={t('slaPolicy.problem.title')}>
        <VStack gap={3}>
          <FormAlert message={alert} />
          <Text type="supporting">{t('slaPolicy.problem.hint')}</Text>
          {PROBLEM_IMPACTS.map((impact) => (
            <VStack key={impact} gap={1}>
              <Text type="label">{tp(`levels.${impact}`)}</Text>
              <HStack gap={2} wrap="wrap">
                <NumberInput
                  label={`${tp(`levels.${impact}`)} ${t('slaPolicy.targetMinutes')}`}
                  isLabelHidden
                  isIntegerOnly
                  hasClear
                  width={INPUT_WIDTH}
                  units={t('slaPolicy.minutesUnit')}
                  value={cells[impact]?.minutes ?? null}
                  onChange={(value: number | null) => setCell(impact, { minutes: value })}
                />
                <NumberInput
                  label={`${tp(`levels.${impact}`)} ${t('slaPolicy.warningPercent')}`}
                  isLabelHidden
                  isIntegerOnly
                  hasClear
                  width={INPUT_WIDTH}
                  units={t('slaPolicy.percentUnit')}
                  value={cells[impact]?.percent ?? null}
                  onChange={(value: number | null) => setCell(impact, { percent: value })}
                />
              </HStack>
              <DurationHint minutes={cells[impact]?.minutes ?? null} />
            </VStack>
          ))}
          <HStack hAlign="end">
            <Button type="submit" label={t('slaPolicy.problem.save')} variant="primary" isLoading={update.isPending} />
          </HStack>
        </VStack>
      </SectionCard>
    </form>
  );
}

export function SlaPolicyPage() {
  const { t } = useTranslation('admin');
  const policy = useSlaPolicy();
  const problemTargets = useProblemTargets();
  const [policyDirty, setPolicyDirty] = useState(false);
  const [problemDirty, setProblemDirty] = useState(false);
  return (
    <VStack gap={4}>
      <PageHeader
        icon={ROUTE_META.adminSlaPolicy.icon}
        titleOverride={t('slaPolicy.title')}
        description={policy.data ? t('slaPolicy.version', { number: policy.data.number }) : undefined}
      />
      {policy.isPending && <LoadingState rows={SKELETON_ROWS} />}
      {policy.isError && <ErrorState error={policy.error} onRetry={() => void policy.refetch()} />}
      {policy.data && <PolicyForm key={policy.data.versionId} policy={policy.data} onDirtyChange={setPolicyDirty} />}
      {problemTargets.isPending && <LoadingState rows={PROBLEM_SKELETON_ROWS} />}
      {problemTargets.isError && <ErrorState error={problemTargets.error} onRetry={() => void problemTargets.refetch()} />}
      {problemTargets.data && <ProblemTargetsForm key={problemTargets.data.version} data={problemTargets.data} onDirtyChange={setProblemDirty} />}
      <UnsavedChangesGuard when={policyDirty || problemDirty} />
    </VStack>
  );
}
