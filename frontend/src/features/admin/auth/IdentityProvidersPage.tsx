/**
 * @input Nothing; search and state come from the URL query.
 * @output "Kimlik sağlayıcıları": every login provider with its type, domains, state and last test, the order on the
 *   login page, open and close, and the local admin path (ADR-0063).
 * @position `/admin/identity-providers`, admin only.
 */
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Selector } from '@astryxdesign/core/Selector';
import { StackItem } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { Tooltip } from '@astryxdesign/core/Tooltip';
import { VStack } from '@astryxdesign/core/VStack';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';

import { describeError } from '../../../shared/api/errorMessage';
import { ListStatus } from '../../../shared/feedback/ListStatus';
import { formatDateTime } from '../../../shared/lib/format';
import { DataList, type DataColumn } from '../../../shared/list/DataList';
import { ListToolbar } from '../../../shared/list/ListToolbar';
import { useListParams } from '../../../shared/list/useListParams';
import { PageHeader } from '../../../shared/navigation/PageHeader';
import { ROUTE_META } from '../../../shared/navigation/routeMeta';
import { SectionCard } from '../../../shared/page/SectionCard';
import { ROUTES } from '../../../shared/routes';
import { Icons } from '../../../shared/ui/icons';
import { recordActionLabel } from '../../../shared/ui/recordActionLabel';
import { useSession } from '../../auth/session';

import { canEnable, isBuiltIn, useAuthProviders, useOrderProviders, type AuthProvider } from './api';
import { ToggleProviderDialog } from './ProviderDialogs';
import { ProviderStatus } from './ProviderStatus';

const FILTER_KEYS = ['status'] as const;
const STATUS_FILTERS = ['enabled', 'disabled'] as const;
/** Three buttons fit on one line. */
const ACTIONS_GROW = 2.5;
const SKELETON_ROWS = 3;
const LIST_SEPARATOR = ', ';
const META_SEPARATOR = ' · ';
const LOCALE = 'tr';

const domainNames = (provider: AuthProvider) => provider.domains.map((item) => item.domain).join(LIST_SEPARATOR);

/** The local admin path stays visible next to the providers. */
function LocalAdminNote() {
  const { t } = useTranslation('admin');
  const me = useSession();
  return (
    <SectionCard title={t('identityProviders.localAdmin.title')}>
      <Text type="supporting">{t('identityProviders.localAdmin.note')}</Text>
      {!me.hasLocalPassword && <Banner status="warning" title={t('identityProviders.localAdmin.missing')} />}
    </SectionCard>
  );
}

interface RowActionsProps {
  provider: AuthProvider;
  /** Absent for the first provider and while a filter hides a part of the order. */
  onMoveUp?: () => void;
  isMoving: boolean;
  onToggle: () => void;
}

function RowActions({ provider, onMoveUp, isMoving, onToggle }: RowActionsProps) {
  const { t } = useTranslation('admin');
  const { t: tc } = useTranslation();
  const navigate = useNavigate();
  const name = provider.displayName;
  const toggleLabel = provider.isEnabled ? t('identityProviders.disable') : t('identityProviders.enable');
  const isBlocked = !provider.isEnabled && !canEnable(provider);
  return (
    <HStack gap={2} wrap="wrap">
      {onMoveUp !== undefined && (
        <Button
          label={t('identityProviders.moveUp')}
          aria-label={recordActionLabel(t('identityProviders.moveUp'), name)}
          size="sm"
          variant="ghost"
          isDisabled={isMoving}
          onClick={onMoveUp}
        />
      )}
      {!isBuiltIn(provider) && (
        <Button
          label={tc('actions.edit')}
          aria-label={recordActionLabel(tc('actions.edit'), name)}
          size="sm"
          variant="secondary"
          onClick={() => void navigate(`${ROUTES.adminIdentityProviders}/${provider.id}`)}
        />
      )}
      <Tooltip content={t('identityProviders.testFirst')} isEnabled={isBlocked}>
        <Button
          label={toggleLabel}
          aria-label={recordActionLabel(toggleLabel, name)}
          size="sm"
          variant={provider.isEnabled ? 'ghost' : 'secondary'}
          isDisabled={isBlocked}
          onClick={onToggle}
        />
      </Tooltip>
    </HStack>
  );
}

export function IdentityProvidersPage() {
  const { t } = useTranslation('admin');
  const { t: tc } = useTranslation();
  const navigate = useNavigate();
  const list = useListParams(FILTER_KEYS);
  const providers = useAuthProviders();
  const order = useOrderProviders();
  const [toggling, setToggling] = useState<AuthProvider | null>(null);

  const status = STATUS_FILTERS.find((value) => value === list.filters.status);
  const search = list.search.trim().toLocaleLowerCase(LOCALE);
  const all = providers.data ?? [];
  const shown = all.filter(
    (provider) =>
      (status === undefined || provider.isEnabled === (status === 'enabled')) &&
      [provider.displayName, ...provider.domains.map((item) => item.domain)].some((text) => text.toLocaleLowerCase(LOCALE).includes(search)),
  );

  const lastTest = (provider: AuthProvider) => {
    if (provider.lastTestAt === null) return isBuiltIn(provider) ? tc('none') : t('identityProviders.never');
    const time = formatDateTime(provider.lastTestAt);
    return provider.lastTestError === null ? time : t('identityProviders.lastTestFailed', { time });
  };
  const moveUp = (provider: AuthProvider) => {
    const ids = all.map((item) => item.id);
    const position = ids.indexOf(provider.id);
    ids.splice(position, 1);
    ids.splice(position - 1, 0, provider.id);
    order.mutate(ids);
  };
  const actions = (provider: AuthProvider) => (
    <RowActions
      provider={provider}
      isMoving={order.isPending}
      onMoveUp={list.activeCount > 0 || all[0]?.id === provider.id ? undefined : () => moveUp(provider)}
      onToggle={() => setToggling(provider)}
    />
  );

  const columns: DataColumn<AuthProvider>[] = [
    { key: 'name', header: t('identityProviders.columns.name'), renderCell: (item) => <Text type="label">{item.displayName}</Text> },
    { key: 'type', header: t('identityProviders.columns.type'), renderCell: (item) => t(`identityProviders.types.${item.type}`) },
    { key: 'domains', header: t('identityProviders.columns.domains'), renderCell: (item) => <Text wordBreak="break-word">{domainNames(item) || tc('none')}</Text> },
    { key: 'status', header: t('identityProviders.columns.status'), renderCell: (item) => <ProviderStatus provider={item} /> },
    { key: 'lastTest', header: t('identityProviders.columns.lastTest'), renderCell: lastTest },
    { key: 'updatedAt', header: t('identityProviders.columns.updatedAt'), renderCell: (item) => formatDateTime(item.updatedAt) },
    { key: 'actions', header: t('identityProviders.columns.actions'), grow: ACTIONS_GROW, renderCell: actions },
  ];

  const renderCard = (provider: AuthProvider) => (
    <VStack gap={2}>
      <HStack gap={2} hAlign="between" vAlign="start">
        <StackItem size="fill">
          <Text type="label">{provider.displayName}</Text>
        </StackItem>
        <StackItem>
          <ProviderStatus provider={provider} />
        </StackItem>
      </HStack>
      <Text type="supporting" wordBreak="break-word">
        {[t(`identityProviders.types.${provider.type}`), domainNames(provider)].filter((text) => text !== '').join(META_SEPARATOR)}
      </Text>
      {!isBuiltIn(provider) && <Text type="supporting">{`${t('identityProviders.columns.lastTest')}: ${lastTest(provider)}`}</Text>}
      {actions(provider)}
    </VStack>
  );

  return (
    <VStack gap={4}>
      <PageHeader
        icon={ROUTE_META.adminIdentityProviders.icon}
        description={t('identityProviders.intro')}
        actions={
          <Button
            label={t('identityProviders.new')}
            variant="primary"
            icon={<Icon icon={Icons.plus} />}
            onClick={() => void navigate(ROUTES.adminIdentityProviderNew)}
          />
        }
      />
      <ListToolbar
        title={t('identityProviders.listCaption')}
        search={list.search}
        searchLabel={t('identityProviders.searchLabel')}
        onSearchChange={list.setSearch}
        activeCount={list.activeCount}
        onClear={list.clear}
        filters={
          <Selector
            label={t('identityProviders.statusFilter')}
            placeholder={tc('status.all')}
            value={status ?? ''}
            options={STATUS_FILTERS.map((value) => ({ value, label: t(`identityProviders.status.${value}`) }))}
            onChange={(value) => list.setFilter('status', value)}
          />
        }
      />
      {order.error && <Banner status="error" title={describeError(order.error)} />}
      <Card padding={0}>
        <ListStatus
          isPending={providers.isPending}
          isError={providers.isError}
          error={providers.error}
          count={providers.data === undefined ? undefined : shown.length}
          activeCount={list.activeCount}
          onClear={list.clear}
          onRetry={() => void providers.refetch()}
          rows={SKELETON_ROWS}
        />
        {shown.length > 0 && <DataList items={shown} columns={columns} getKey={(item) => item.id} renderCard={renderCard} caption={t('identityProviders.listCaption')} />}
      </Card>
      <LocalAdminNote />
      {toggling !== null && <ToggleProviderDialog provider={toggling} onClose={() => setToggling(null)} />}
    </VStack>
  );
}
