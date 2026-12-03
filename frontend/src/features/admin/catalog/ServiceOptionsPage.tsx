/**
 * @input admin service options, active request types and services from the API
 * @output the "Hizmet seçenekleri" list with create, edit and (de)activate dialogs
 * @position admin entry, service catalogue group (ADR-0048)
 */
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { StackItem } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { VStack } from '@astryxdesign/core/VStack';
import { zodResolver } from '@hookform/resolvers/zod';
import { useMemo, useState } from 'react';
import { useForm } from 'react-hook-form';
import { useTranslation } from 'react-i18next';
import { z } from 'zod';

import { applyServerErrors, describeError, isHandledByFields } from '../../../shared/api/errorMessage';
import { ERROR_CODES } from '../../../shared/api/errors';
import { ConfirmDialog } from '../../../shared/feedback/ConfirmDialog';
import { FormDialog } from '../../../shared/feedback/FormDialog';
import { ListStatus } from '../../../shared/feedback/ListStatus';
import { FormNumberInput, FormSelector, FormTextArea, FormTextInput } from '../../../shared/form/formFields';
import { DataList, type DataColumn } from '../../../shared/list/DataList';
import { ListToolbar } from '../../../shared/list/ListToolbar';
import { useListParams } from '../../../shared/list/useListParams';
import { PageHeader } from '../../../shared/navigation/PageHeader';
import { ROUTE_META } from '../../../shared/navigation/routeMeta';
import { ActiveToken } from '../../../shared/page/ActiveToken';
import { RecordActions } from '../../../shared/page/RecordActions';
import { Icons } from '../../../shared/ui/icons';
import { useActiveServiceOptions } from '../../services/serviceApi';
import { filterRows, readStatusFilter, STATUS_FILTER_KEY } from '../shared/statusFilter';
import { StatusFilterSelector } from '../shared/StatusFilterSelector';

import { useRequestTypes, useSaveServiceOption, useServiceOptions, useSetServiceOptionActive, type ServiceOptionItem } from './api';

/** Mirror backend ServiceOption.TitleMaxLength, SummaryMaxLength and MaxSortOrder. */
const TITLE_MAX_LENGTH = 150;
const SUMMARY_MAX_LENGTH = 300;
const MAX_SORT_ORDER = 999;
const SKELETON_ROWS = 5;
const FILTER_KEYS = [STATUS_FILTER_KEY] as const;
const NO_SERVICE = '';

const schema = z.object({
  title: z.string().trim().min(1, ERROR_CODES.required).max(TITLE_MAX_LENGTH, ERROR_CODES.tooLong),
  summary: z.string().trim().max(SUMMARY_MAX_LENGTH, ERROR_CODES.tooLong),
  requestTypeId: z.string().min(1, ERROR_CODES.required),
  serviceId: z.string(),
  sortOrder: z.number().int().min(0).max(MAX_SORT_ORDER),
});
type Values = z.infer<typeof schema>;

const FORM_FIELDS = ['title', 'summary', 'requestTypeId', 'serviceId', 'sortOrder'] as const;
const CODE_FIELDS = { [ERROR_CODES.serviceOptionTitleTaken]: 'title' } as const;

function ServiceOptionFormDialog({ option, onClose }: { option: ServiceOptionItem | null; onClose: () => void }) {
  const { t } = useTranslation('admin');
  const { t: tc } = useTranslation();
  const save = useSaveServiceOption();
  const types = useRequestTypes();
  const activeServices = useActiveServiceOptions(true);
  // An option keeps its deactivated service until the admin picks another one.
  const currentServiceId = option?.serviceId;
  const currentServiceName = option?.serviceName;
  const services = useMemo(
    () =>
      currentServiceId == null || currentServiceName == null || activeServices.some((s) => s.value === currentServiceId)
        ? activeServices
        : [{ value: currentServiceId, label: currentServiceName }, ...activeServices],
    [activeServices, currentServiceId, currentServiceName],
  );
  const typeOptions = useMemo(
    () => (types.data ?? []).filter((r) => r.isActive || r.id === option?.requestTypeId).map((r) => ({ value: r.id, label: r.name })),
    [types.data, option?.requestTypeId],
  );
  const {
    control,
    handleSubmit,
    setError,
    formState: { isDirty },
  } = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: {
      title: option?.title ?? '',
      summary: option?.summary ?? '',
      requestTypeId: option?.requestTypeId ?? '',
      serviceId: option?.serviceId ?? NO_SERVICE,
      sortOrder: option?.sortOrder ?? 0,
    },
  });
  const onSubmit = handleSubmit((v) =>
    save.mutate(
      {
        id: option?.id ?? null,
        version: option?.version ?? 0,
        title: v.title,
        summary: v.summary === '' ? null : v.summary,
        requestTypeId: v.requestTypeId,
        serviceId: v.serviceId === NO_SERVICE ? null : v.serviceId,
        sortOrder: v.sortOrder,
      },
      { onSuccess: onClose, onError: (error) => applyServerErrors(error, setError, FORM_FIELDS, CODE_FIELDS) },
    ),
  );
  const alert = save.error && !isHandledByFields(save.error, FORM_FIELDS, CODE_FIELDS) ? describeError(save.error) : null;

  return (
    <FormDialog
      isDirty={isDirty}
      title={option === null ? t('serviceOptions.new') : t('serviceOptions.edit')}
      submitLabel={option === null ? tc('actions.create') : tc('actions.save')}
      isPending={save.isPending}
      alert={alert}
      onSubmit={(event) => void onSubmit(event)}
      onClose={onClose}
    >
      <FormTextInput control={control} name="title" label={t('serviceOptions.fields.title')} autoComplete="off" isRequired />
      <FormTextArea control={control} name="summary" label={t('serviceOptions.fields.summary')} description={t('serviceOptions.fields.summaryHint')} />
      <FormSelector control={control} name="requestTypeId" label={t('serviceOptions.fields.requestType')} options={typeOptions} isRequired />
      <FormSelector control={control} name="serviceId" label={t('serviceOptions.fields.service')} options={services} placeholder={t('serviceOptions.noService')} isClearable />
      <FormNumberInput control={control} name="sortOrder" label={t('serviceOptions.fields.sortOrder')} min={0} max={MAX_SORT_ORDER} isIntegerOnly />
    </FormDialog>
  );
}

export function ServiceOptionsPage() {
  const { t } = useTranslation('admin');
  const { t: tc } = useTranslation();
  const list = useListParams(FILTER_KEYS);
  const status = readStatusFilter(list.filters.status);
  const options = useServiceOptions();
  const setActive = useSetServiceOptionActive();
  const [form, setForm] = useState<{ option: ServiceOptionItem | null } | null>(null);
  const [toggling, setToggling] = useState<ServiceOptionItem | null>(null);
  const rows = options.data === undefined ? undefined : filterRows(options.data, list.search, status, (o) => `${o.title} ${o.requestTypeName}`);

  const requestType = (o: ServiceOptionItem) => (
    <HStack gap={2} vAlign="center" wrap="wrap">
      <Text>{o.requestTypeName}</Text>
      {!o.requestTypeActive && <Token size="sm" color="orange" label={t('serviceOptions.requestTypeInactive')} />}
    </HStack>
  );
  const actions = (o: ServiceOptionItem) => (
    <RecordActions
      name={o.title}
      isActive={o.isActive}
      onEdit={() => setForm({ option: o })}
      onToggle={() => {
        setActive.reset();
        setToggling(o);
      }}
    />
  );
  const columns: DataColumn<ServiceOptionItem>[] = [
    { key: 'title', header: t('serviceOptions.columns.title'), renderCell: (o) => <Text type="label">{o.title}</Text> },
    { key: 'requestType', header: t('serviceOptions.columns.requestType'), renderCell: requestType },
    { key: 'service', header: t('serviceOptions.columns.service'), renderCell: (o) => o.serviceName ?? t('serviceOptions.noService') },
    { key: 'sortOrder', header: t('serviceOptions.columns.sortOrder'), renderCell: (o) => o.sortOrder },
    { key: 'status', header: t('serviceOptions.columns.status'), renderCell: (o) => <ActiveToken isActive={o.isActive} /> },
    { key: 'actions', header: t('serviceOptions.columns.actions'), renderCell: actions },
  ];
  const renderCard = (o: ServiceOptionItem) => (
    <VStack gap={2}>
      <HStack gap={2} hAlign="between" vAlign="start">
        <StackItem size="fill">
          <VStack gap={0}>
            <Text type="label" wordBreak="break-word">
              {o.title}
            </Text>
            {requestType(o)}
            <Text type="supporting">{o.serviceName ?? t('serviceOptions.noService')}</Text>
          </VStack>
        </StackItem>
        <StackItem><ActiveToken isActive={o.isActive} /></StackItem>
      </HStack>
      {actions(o)}
    </VStack>
  );

  return (
    <VStack gap={4}>
      <PageHeader
        icon={ROUTE_META.adminServiceOptions.icon}
        titleOverride={t('serviceOptions.title')}
        actions={<Button label={t('serviceOptions.new')} variant="primary" icon={<Icon icon={Icons.plus} />} onClick={() => setForm({ option: null })} />}
      />
      <ListToolbar
        title={t('serviceOptions.title')}
        search={list.search}
        searchLabel={t('serviceOptions.searchLabel')}
        onSearchChange={list.setSearch}
        activeCount={list.activeCount}
        onClear={list.clear}
        filters={<StatusFilterSelector value={status} onChange={(value) => list.setFilter(STATUS_FILTER_KEY, value)} />}
      />
      <Card padding={0}>
        <ListStatus isPending={options.isPending} isError={options.isError} error={options.error} count={rows?.length} activeCount={list.activeCount} onClear={list.clear} onRetry={() => void options.refetch()} firstUseMessage={t('serviceOptions.firstUse')} rows={SKELETON_ROWS} />
        {rows !== undefined && rows.length > 0 && <DataList items={rows} columns={columns} getKey={(o) => o.id} renderCard={renderCard} caption={t('serviceOptions.listCaption')} />}
      </Card>
      {form !== null && <ServiceOptionFormDialog key={form.option?.id ?? 'new'} option={form.option} onClose={() => setForm(null)} />}
      {toggling !== null && (
        <ConfirmDialog
          title={toggling.isActive ? tc('actions.deactivate') : tc('actions.reactivate')}
          message={toggling.isActive ? t('serviceOptions.confirmDeactivate', { name: toggling.title }) : t('serviceOptions.confirmReactivate', { name: toggling.title })}
          confirmLabel={tc('actions.confirm')}
          variant={toggling.isActive ? 'danger' : 'primary'}
          isPending={setActive.isPending}
          error={setActive.error}
          onConfirm={() => setActive.mutate({ id: toggling.id, version: toggling.version, isActive: !toggling.isActive }, { onSuccess: () => setToggling(null) })}
          onCancel={() => setToggling(null)}
        />
      )}
    </VStack>
  );
}
