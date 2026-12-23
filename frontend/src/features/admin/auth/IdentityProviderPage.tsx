/**
 * @input The provider id from the route; the new page takes nothing.
 * @output One login provider: its state with test, open, close and remove, its settings and its email domains. The
 *   new page asks for the type and then shows the same settings form.
 * @position `/admin/identity-providers/new` and `/admin/identity-providers/:id`, admin only.
 */
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Selector } from '@astryxdesign/core/Selector';
import { Tooltip } from '@astryxdesign/core/Tooltip';
import { VStack } from '@astryxdesign/core/VStack';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';

import { describeError, translateErrorCode } from '../../../shared/api/errorMessage';
import { ERROR_CODES } from '../../../shared/api/errors';
import { ErrorState, LoadingState } from '../../../shared/feedback/States';
import { UnsavedChangesGuard } from '../../../shared/feedback/UnsavedChangesGuard';
import { formatDateTime } from '../../../shared/lib/format';
import { useBreadcrumbLabel } from '../../../shared/navigation/breadcrumbLabels';
import { PageHeader } from '../../../shared/navigation/PageHeader';
import { ROUTE_META } from '../../../shared/navigation/routeMeta';
import { SectionCard } from '../../../shared/page/SectionCard';
import { ROUTES } from '../../../shared/routes';

import { canEnable, isBuiltIn, useAuthProviders, useTestProvider, type AuthProvider } from './api';
import { RemoveProviderDialog, ToggleProviderDialog } from './ProviderDialogs';
import { ProviderDomains } from './ProviderDomains';
import { ProviderForm, type ConfigurableType } from './ProviderForms';
import { ProviderStatus } from './ProviderStatus';

const TYPES = ['ldap', 'entra', 'oidc'] as const satisfies readonly ConfigurableType[];

export function NewIdentityProviderPage() {
  const { t } = useTranslation('admin');
  const navigate = useNavigate();
  const [type, setType] = useState<ConfigurableType>('ldap');
  const [isDirty, setIsDirty] = useState(false);
  return (
    <VStack gap={4}>
      <PageHeader icon={ROUTE_META.adminIdentityProviderNew.icon} />
      {/* The only way from here to another provider page is the one just created. */}
      <UnsavedChangesGuard isDirty={isDirty} when={({ nextLocation }) => isDirty && !nextLocation.pathname.startsWith(`${ROUTES.adminIdentityProviders}/`)} />
      <SectionCard title={t('identityProviders.settings')}>
        <Selector
          label={t('identityProviders.fields.type')}
          value={type}
          options={TYPES.map((value) => ({ value, label: t(`identityProviders.types.${value}`) }))}
          onChange={(value) => setType(TYPES.find((item) => item === value) ?? type)}
        />
        <ProviderForm
          key={type}
          type={type}
          provider={null}
          onDirtyChange={setIsDirty}
          onSaved={(saved) => void navigate(`${ROUTES.adminIdentityProviders}/${saved.id}`)}
        />
      </SectionCard>
    </VStack>
  );
}

function TestResult({ test }: { test: ReturnType<typeof useTestProvider> }) {
  const { t } = useTranslation('admin');
  if (test.error) return <Banner status="error" title={describeError(test.error)} />;
  if (test.data === undefined) return null;
  if (!test.data.ok) return <Banner status="error" title={translateErrorCode(test.data.errorCode ?? ERROR_CODES.unexpected)} />;
  return test.data.secretConfirmed ? (
    <Banner status="success" title={t('identityProviders.testOk')} />
  ) : (
    <Banner status="warning" title={t('identityProviders.testOkSecretUnknown')} />
  );
}

function ProviderState({ provider, isDirty }: { provider: AuthProvider; isDirty: boolean }) {
  const { t } = useTranslation('admin');
  const navigate = useNavigate();
  const test = useTestProvider(provider.id);
  const [dialog, setDialog] = useState<'toggle' | 'remove' | null>(null);
  const timeOrNever = (value: string | null) => (value === null ? t('identityProviders.never') : formatDateTime(value));
  const isBlocked = !provider.isEnabled && (isDirty || !canEnable(provider));
  return (
    <SectionCard title={t('identityProviders.state')}>
      <MetadataList>
        <MetadataListItem label={t('identityProviders.columns.status')}>
          <ProviderStatus provider={provider} />
        </MetadataListItem>
        <MetadataListItem label={t('identityProviders.columns.type')}>{t(`identityProviders.types.${provider.type}`)}</MetadataListItem>
        {!isBuiltIn(provider) && (
          <>
            <MetadataListItem label={t('identityProviders.lastTest')}>{timeOrNever(provider.lastTestAt)}</MetadataListItem>
            <MetadataListItem label={t('identityProviders.lastSuccessfulTest')}>{timeOrNever(provider.lastSuccessfulTestAt)}</MetadataListItem>
          </>
        )}
      </MetadataList>
      {/* The stored error explains an old failure; a fresh result replaces it. */}
      {test.isIdle && provider.lastTestError !== null && <Banner status="error" title={translateErrorCode(provider.lastTestError)} />}
      <TestResult test={test} />
      <HStack gap={2} wrap="wrap">
        {!isBuiltIn(provider) && (
          <Tooltip content={t('identityProviders.saveFirst')} isEnabled={isDirty}>
            <Button label={t('identityProviders.test')} variant="secondary" isDisabled={isDirty} isLoading={test.isPending} onClick={() => test.mutate()} />
          </Tooltip>
        )}
        <Tooltip content={isDirty ? t('identityProviders.saveFirst') : t('identityProviders.testFirst')} isEnabled={isBlocked}>
          <Button
            label={provider.isEnabled ? t('identityProviders.disable') : t('identityProviders.enable')}
            variant={provider.isEnabled ? 'secondary' : 'primary'}
            isDisabled={isBlocked}
            onClick={() => setDialog('toggle')}
          />
        </Tooltip>
        {!isBuiltIn(provider) && (
          <Tooltip content={t('identityProviders.disableFirst')} isEnabled={provider.isEnabled}>
            <Button label={t('identityProviders.remove')} variant="destructive" isDisabled={provider.isEnabled} onClick={() => setDialog('remove')} />
          </Tooltip>
        )}
      </HStack>
      {dialog === 'toggle' && <ToggleProviderDialog provider={provider} onClose={() => setDialog(null)} />}
      {dialog === 'remove' && (
        <RemoveProviderDialog provider={provider} onRemoved={() => void navigate(ROUTES.adminIdentityProviders)} onClose={() => setDialog(null)} />
      )}
    </SectionCard>
  );
}

function ProviderDetail({ provider, providers }: { provider: AuthProvider; providers: AuthProvider[] }) {
  const { t } = useTranslation('admin');
  const [isFormDirty, setIsFormDirty] = useState(false);
  const [areDomainsDirty, setAreDomainsDirty] = useState(false);
  const { type, displayName, ldap, entra, oidc, domains } = provider;
  return (
    <>
      <UnsavedChangesGuard when={isFormDirty || areDomainsDirty} />
      <ProviderState provider={provider} isDirty={isFormDirty} />
      {type !== 'local' && (
        <>
          {/* Keyed by the saved values: a test or a domain change gives a new version but must not clear typed text. */}
          <SectionCard title={t('identityProviders.settings')}>
            <ProviderForm
              key={JSON.stringify([displayName, ldap, entra, oidc])}
              type={type}
              provider={provider}
              onDirtyChange={setIsFormDirty}
              onSaved={() => undefined}
            />
          </SectionCard>
          <ProviderDomains key={JSON.stringify(domains)} provider={provider} providers={providers} onDirtyChange={setAreDomainsDirty} />
        </>
      )}
    </>
  );
}

export function IdentityProviderPage() {
  const { t } = useTranslation('admin');
  const { id } = useParams();
  const navigate = useNavigate();
  const providers = useAuthProviders();
  const provider = providers.data?.find((item) => item.id === id);
  useBreadcrumbLabel('adminIdentityProvider', provider?.displayName);
  return (
    <VStack gap={4}>
      <PageHeader icon={ROUTE_META.adminIdentityProvider.icon} titleOverride={provider?.displayName} />
      {providers.isPending && <LoadingState />}
      {providers.isError && <ErrorState error={providers.error} onRetry={() => void providers.refetch()} />}
      {providers.data !== undefined && provider === undefined && (
        <Banner
          status="warning"
          title={t('identityProviders.notFound')}
          endContent={<Button label={t('identityProviders.backToList')} variant="ghost" size="sm" onClick={() => void navigate(ROUTES.adminIdentityProviders)} />}
        />
      )}
      {provider !== undefined && <ProviderDetail provider={provider} providers={providers.data ?? []} />}
    </VStack>
  );
}
