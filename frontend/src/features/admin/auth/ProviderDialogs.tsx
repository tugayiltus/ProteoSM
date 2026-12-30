/**
 * @input The provider to open, close or remove, and the close callback.
 * @output The confirm dialog, with the number of people the action touches.
 * @position Opened from the provider list and the provider page.
 */
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { useTranslation } from 'react-i18next';

import { ConfirmDialog } from '../../../shared/feedback/ConfirmDialog';
import { ErrorState } from '../../../shared/feedback/States';

import { useProviderImpact, useRemoveProvider, useToggleProvider, type AuthProvider } from './api';

type ImpactCount = 'linkedUsers' | 'setPasswordLinks';

function Impact({ impact, count }: { impact: ReturnType<typeof useProviderImpact>; count: ImpactCount }) {
  const { t } = useTranslation('admin');
  return (
    <VStack gap={2}>
      {impact.isError && <ErrorState error={impact.error} />}
      {impact.data && <Text type="supporting">{t(`identityProviders.${count}`, { total: impact.data[count] })}</Text>}
    </VStack>
  );
}

export function ToggleProviderDialog({ provider, onClose }: { provider: AuthProvider; onClose: () => void }) {
  const { t } = useTranslation('admin');
  const { t: tc } = useTranslation();
  const impact = useProviderImpact(provider.id);
  const toggle = useToggleProvider(provider);
  const { isEnabled, displayName: name } = provider;
  // Opening mails links only for local sign-in; the links of a company account do not change.
  const count: ImpactCount | null = isEnabled ? 'linkedUsers' : provider.type === 'local' ? 'setPasswordLinks' : null;
  return (
    <ConfirmDialog
      title={isEnabled ? t('identityProviders.disable') : t('identityProviders.enable')}
      message={isEnabled ? t('identityProviders.confirmDisable', { name }) : t('identityProviders.confirmEnable', { name })}
      details={count === null ? undefined : <Impact impact={impact} count={count} />}
      confirmLabel={tc('actions.confirm')}
      variant={isEnabled ? 'danger' : 'primary'}
      isPending={toggle.isPending || (count !== null && impact.isPending)}
      error={toggle.error}
      onConfirm={() => toggle.mutate(undefined, { onSuccess: onClose })}
      onCancel={onClose}
    />
  );
}

export function RemoveProviderDialog({ provider, onRemoved, onClose }: { provider: AuthProvider; onRemoved: () => void; onClose: () => void }) {
  const { t } = useTranslation('admin');
  const impact = useProviderImpact(provider.id);
  const remove = useRemoveProvider(provider);
  return (
    <ConfirmDialog
      title={t('identityProviders.remove')}
      message={t('identityProviders.confirmRemove', { name: provider.displayName })}
      details={<Impact impact={impact} count="linkedUsers" />}
      confirmLabel={t('identityProviders.removeConfirmLabel')}
      variant="danger"
      isPending={remove.isPending || impact.isPending}
      error={remove.error}
      onConfirm={() => remove.mutate(undefined, { onSuccess: onRemoved })}
      onCancel={onClose}
    />
  );
}
