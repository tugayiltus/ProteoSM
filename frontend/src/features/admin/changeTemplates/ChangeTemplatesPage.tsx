/**
 * @input Nothing; loads the change templates.
 * @output The templates with team, task count, revision and state; create and edit.
 * @position `/admin/change-templates`, inside the admin shell (ADR-0055).
 */
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';

import { EmptyState, ErrorState, LoadingState } from '../../../shared/feedback/States';
import { DataList, type DataColumn } from '../../../shared/list/DataList';
import { PageHeader } from '../../../shared/navigation/PageHeader';
import { ROUTE_META } from '../../../shared/navigation/routeMeta';
import { ActiveToken } from '../../../shared/page/ActiveToken';
import { Icons } from '../../../shared/ui/icons';
import { recordActionLabel } from '../../../shared/ui/recordActionLabel';

import { useChangeTemplates, type ChangeTemplate } from './api';
import { ChangeTemplateFormDialog } from './ChangeTemplateFormDialog';

export function ChangeTemplatesPage() {
  const { t } = useTranslation('admin');
  const { t: tc } = useTranslation();
  const list = useChangeTemplates();
  const [form, setForm] = useState<{ template: ChangeTemplate | null } | null>(null);
  const team = (x: ChangeTemplate) => x.ownerTeamName ?? tc('none');
  const editButton = (x: ChangeTemplate) => (
    <Button label={tc('actions.edit')} aria-label={recordActionLabel(tc('actions.edit'), x.name)} size="sm" variant="secondary" onClick={() => setForm({ template: x })} />
  );
  const columns: DataColumn<ChangeTemplate>[] = [
    { key: 'name', header: t('changeTemplates.fields.name'), renderCell: (x) => <Text type="label">{x.name}</Text> },
    { key: 'team', header: t('changeTemplates.fields.ownerTeam'), renderCell: team },
    { key: 'tasks', header: t('changeTemplates.fields.tasks'), renderCell: (x) => x.tasks.length },
    { key: 'revision', header: t('changeTemplates.fields.revision'), renderCell: (x) => x.revision },
    { key: 'status', header: t('changeTemplates.status'), renderCell: (x) => <ActiveToken isActive={x.isActive} /> },
    { key: 'actions', header: t('changeTemplates.actions'), renderCell: editButton },
  ];
  const renderCard = (x: ChangeTemplate) => (
    <VStack gap={2}>
      <HStack gap={2} hAlign="between" vAlign="start">
        <Text type="label" wordBreak="break-word">
          {x.name}
        </Text>
        <ActiveToken isActive={x.isActive} />
      </HStack>
      <Text type="supporting">{t('changeTemplates.cardMeta', { team: team(x), count: x.tasks.length, revision: x.revision })}</Text>
      <HStack>{editButton(x)}</HStack>
    </VStack>
  );
  return (
    <VStack gap={4}>
      <PageHeader
        icon={ROUTE_META.adminChangeTemplates.icon}
        titleOverride={t('changeTemplates.title')}
        actions={<Button label={t('changeTemplates.new')} variant="primary" icon={<Icon icon={Icons.plus} />} onClick={() => setForm({ template: null })} />}
      />
      <Card padding={0}>
        {list.isPending && <LoadingState />}
        {list.isError && <ErrorState error={list.error} onRetry={() => void list.refetch()} />}
        {list.data?.length === 0 && <EmptyState message={t('changeTemplates.empty')} />}
        {list.data !== undefined && list.data.length > 0 && (
          <DataList items={list.data} columns={columns} getKey={(x) => x.id} renderCard={renderCard} caption={t('changeTemplates.title')} />
        )}
      </Card>
      {form !== null && <ChangeTemplateFormDialog template={form.template} onClose={() => setForm(null)} />}
    </VStack>
  );
}
