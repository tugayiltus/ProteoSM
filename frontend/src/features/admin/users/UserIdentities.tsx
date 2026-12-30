/**
 * @input The user id.
 * @output "Bağlı kimlikler": the company accounts of the user, remove with confirmation, and the time-limited
 *   permission for a new link (ADR-0063).
 * @position User form dialog, on edit.
 */
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack } from '@astryxdesign/core/HStack';
import { StackItem } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';

import { describeError } from '../../../shared/api/errorMessage';
import { ConfirmDialog } from '../../../shared/feedback/ConfirmDialog';
import { ErrorState, LoadingState } from '../../../shared/feedback/States';
import { formatDateTime } from '../../../shared/lib/format';
import { recordActionLabel } from '../../../shared/ui/recordActionLabel';

import { useAllowIdentityLink, useRemoveIdentity, useUserIdentities } from './api';

export function UserIdentities({ userId }: { userId: string }) {
  const { t } = useTranslation('admin');
  const { t: tc } = useTranslation();
  const titleId = useId();
  const identities = useUserIdentities(userId);
  const remove = useRemoveIdentity(userId);
  const allow = useAllowIdentityLink(userId);
  const [removing, setRemoving] = useState<{ id: string; providerName: string } | null>(null);
  const { items = [], linkAllowedUntil = null } = identities.data ?? {};
  return (
    <VStack gap={3} role="region" aria-labelledby={titleId}>
      <Heading level={3} id={titleId}>
        {t('users.identities.title')}
      </Heading>
      {identities.isPending && <LoadingState rows={1} />}
      {identities.isError && <ErrorState error={identities.error} onRetry={() => void identities.refetch()} />}
      {identities.isSuccess && items.length === 0 && <Text type="supporting">{t('users.identities.empty')}</Text>}
      {items.map((item) => (
        <HStack key={item.id} gap={2} hAlign="between" vAlign="center" wrap="wrap">
          <StackItem size="fill">
            <VStack gap={1}>
              <Text type="label">{item.providerName}</Text>
              <Text type="supporting">{t('users.identities.linkedAt', { time: formatDateTime(item.linkedAt) })}</Text>
              <Text type="supporting">
                {item.lastSignInAt === null ? t('users.identities.noSignIn') : t('users.identities.lastSignIn', { time: formatDateTime(item.lastSignInAt) })}
              </Text>
            </VStack>
          </StackItem>
          <Button
            label={t('users.identities.remove')}
            aria-label={recordActionLabel(t('users.identities.remove'), item.providerName)}
            variant="ghost"
            size="sm"
            onClick={() => setRemoving(item)}
          />
        </HStack>
      ))}
      {allow.error && <Banner status="error" title={describeError(allow.error)} />}
      {linkAllowedUntil !== null && <Banner status="info" title={t('users.identities.allowedUntil', { time: formatDateTime(linkAllowedUntil) })} />}
      {identities.isSuccess && (
        <VStack gap={1}>
          <HStack>
            <Button label={t('users.identities.allow')} variant="secondary" size="sm" isLoading={allow.isPending} onClick={() => allow.mutate()} />
          </HStack>
          <Text type="supporting">{t('users.identities.allowHint')}</Text>
        </VStack>
      )}
      {removing !== null && (
        <ConfirmDialog
          title={t('users.identities.remove')}
          message={t('users.identities.confirmRemove', { provider: removing.providerName })}
          confirmLabel={tc('actions.confirm')}
          variant="danger"
          isPending={remove.isPending}
          error={remove.error}
          onConfirm={() => remove.mutate(removing.id, { onSuccess: () => setRemoving(null) })}
          onCancel={() => setRemoving(null)}
        />
      )}
    </VStack>
  );
}
