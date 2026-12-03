/**
 * @input Service target rows of the policy draft and a setter.
 * @output An editable table of service-specific targets: service, kind, priority, both metrics and the 7/24 switch.
 * @position Inside the SLA policy form, after the default targets (ADR-0050).
 */
import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { useTranslation } from 'react-i18next';

import type { SelectOption } from '../../../shared/form/formFields';
import { DataList, type DataColumn } from '../../../shared/list/DataList';
import { SectionCard } from '../../../shared/page/SectionCard';
import { Icons } from '../../../shared/ui/icons';
import { useServiceFilterOptions } from '../../services/serviceApi';

import { SLA_KINDS, SLA_PRIORITIES, type Priority, type SlaMetric, type TicketKind } from './api';
import { newServiceDraft, type ServiceTargetDraft } from './serviceDrafts';

const INPUT_WIDTH = 120;
const SELECT_WIDTH = 200;

type ServiceColumn = 'service' | 'kind' | 'priority' | SlaMetric | 'alwaysOpen' | 'remove';

interface ServiceCellProps {
  row: ServiceTargetDraft;
  column: ServiceColumn;
  services: SelectOption[];
  onUpdate: (key: string, change: Partial<ServiceTargetDraft>) => void;
  onRemove: (key: string) => void;
}

/** One editable field of a service target row. */
function ServiceCell({ row, column, services, onUpdate, onRemove }: ServiceCellProps) {
  const { t } = useTranslation('admin');
  const { t: tt } = useTranslation('tickets');
  switch (column) {
    case 'service':
      return (
        <Selector
          label={t('slaPolicy.services.service')}
          isLabelHidden
          width={SELECT_WIDTH}
          placeholder={t('slaPolicy.services.choose')}
          options={services}
          value={row.serviceId ?? undefined}
          onChange={(value: string | null) => onUpdate(row.key, { serviceId: value })}
        />
      );
    case 'kind':
      return (
        <Selector
          label={t('slaPolicy.services.kind')}
          isLabelHidden
          options={SLA_KINDS.map((kind) => ({ value: kind, label: tt(`kinds.${kind}`) }))}
          value={row.kind}
          onChange={(value: string | null) => onUpdate(row.key, { kind: (value ?? row.kind) as TicketKind })}
        />
      );
    case 'priority':
      return (
        <Selector
          label={t('slaPolicy.services.priority')}
          isLabelHidden
          options={SLA_PRIORITIES.map((priority) => ({ value: priority, label: tt(`priorities.${priority}`) }))}
          value={row.priority}
          onChange={(value: string | null) => onUpdate(row.key, { priority: (value ?? row.priority) as Priority })}
        />
      );
    case 'first_response':
    case 'resolution': {
      const field = column === 'first_response' ? 'firstResponse' : 'resolution';
      return (
        <NumberInput
          label={`${tt(`sla.metrics.${column}`)} ${t('slaPolicy.targetMinutes')}`}
          isLabelHidden
          isIntegerOnly
          hasClear
          width={INPUT_WIDTH}
          units={t('slaPolicy.minutesUnit')}
          value={row[field]}
          onChange={(value: number | null) => onUpdate(row.key, { [field]: value })}
        />
      );
    }
    case 'alwaysOpen':
      return <CheckboxInput label={t('slaPolicy.services.alwaysOpen')} value={row.alwaysOpen} onChange={(checked: boolean) => onUpdate(row.key, { alwaysOpen: checked })} />;
    case 'remove':
      return <Button label={t('slaPolicy.services.remove')} variant="secondary" size="sm" onClick={() => onRemove(row.key)} />;
  }
}

export function ServiceTargetsSection({ rows, onChange }: { rows: readonly ServiceTargetDraft[]; onChange: (rows: ServiceTargetDraft[]) => void }) {
  const { t } = useTranslation('admin');
  const { t: tt } = useTranslation('tickets');
  // Inactive services stay listed with a mark: a kept row can name one, and the API checks only that it exists.
  const services = useServiceFilterOptions();

  const onUpdate = (key: string, change: Partial<ServiceTargetDraft>) => onChange(rows.map((row) => (row.key === key ? { ...row, ...change } : row)));
  const onRemove = (key: string) => onChange(rows.filter((row) => row.key !== key));
  const add = () => onChange([...rows, newServiceDraft(rows.length + 1)]);
  const cell = (row: ServiceTargetDraft, column: ServiceColumn) => <ServiceCell row={row} column={column} services={services} onUpdate={onUpdate} onRemove={onRemove} />;

  const columns: DataColumn<ServiceTargetDraft>[] = [
    { key: 'service', header: t('slaPolicy.services.service'), renderCell: (row) => cell(row, 'service') },
    { key: 'kind', header: t('slaPolicy.services.kind'), renderCell: (row) => cell(row, 'kind') },
    { key: 'priority', header: t('slaPolicy.services.priority'), renderCell: (row) => cell(row, 'priority') },
    { key: 'first_response', header: tt('sla.metrics.first_response'), renderCell: (row) => cell(row, 'first_response') },
    { key: 'resolution', header: tt('sla.metrics.resolution'), renderCell: (row) => cell(row, 'resolution') },
    { key: 'alwaysOpen', header: t('slaPolicy.services.calendar'), renderCell: (row) => cell(row, 'alwaysOpen') },
    { key: 'remove', header: '', renderCell: (row) => cell(row, 'remove') },
  ];
  const renderCard = (row: ServiceTargetDraft) => (
    <VStack gap={2}>
      {cell(row, 'service')}
      <HStack gap={2} wrap="wrap">
        {cell(row, 'kind')}
        {cell(row, 'priority')}
      </HStack>
      <HStack gap={2} wrap="wrap">
        {cell(row, 'first_response')}
        {cell(row, 'resolution')}
      </HStack>
      {cell(row, 'alwaysOpen')}
      {cell(row, 'remove')}
    </VStack>
  );

  return (
    <SectionCard
      title={t('slaPolicy.services.title')}
      actions={<Button label={t('slaPolicy.services.add')} variant="secondary" size="sm" icon={<Icon icon={Icons.plus} />} onClick={add} />}
    >
      <VStack gap={3}>
        <Text type="supporting">{t('slaPolicy.services.hint')}</Text>
        {rows.length === 0 ? (
          <Text type="supporting">{t('slaPolicy.services.empty')}</Text>
        ) : (
          <DataList items={rows} columns={columns} getKey={(row) => row.key} renderCard={renderCard} caption={t('slaPolicy.services.title')} />
        )}
      </VStack>
    </SectionCard>
  );
}
