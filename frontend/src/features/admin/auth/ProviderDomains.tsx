/**
 * @input A provider, all providers, and the dirty callback.
 * @output The email domains of the provider: add, remove, default or alternative, and save. A domain that another
 *   provider also has asks for confirmation with the MFA warning.
 * @position Provider page.
 */
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { StackItem } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { VStack } from '@astryxdesign/core/VStack';
import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';

import { describeError } from '../../../shared/api/errorMessage';
import { ConfirmDialog } from '../../../shared/feedback/ConfirmDialog';
import { SectionCard } from '../../../shared/page/SectionCard';
import { Icons } from '../../../shared/ui/icons';

import { useSaveDomains, type AuthProvider, type ProviderDomain } from './api';

const LIST_SEPARATOR = ', ';
const LEADING_AT = /^@/;

const normalize = (value: string) => value.trim().replace(LEADING_AT, '').toLowerCase();
const listNames = (domains: ProviderDomain[]) => domains.map((item) => item.domain).join(LIST_SEPARATOR);

interface ProviderDomainsProps {
  provider: AuthProvider;
  providers: AuthProvider[];
  onDirtyChange: (isDirty: boolean) => void;
}

export function ProviderDomains({ provider, providers, onDirtyChange }: ProviderDomainsProps) {
  const { t } = useTranslation('admin');
  const { t: tc } = useTranslation();
  const save = useSaveDomains(provider);
  const [domains, setDomains] = useState(provider.domains);
  const [entry, setEntry] = useState('');
  const [isConfirming, setIsConfirming] = useState(false);

  const isDirty = JSON.stringify(domains) !== JSON.stringify(provider.domains);
  // Synchronizes the page around the editor: its leave guard.
  useEffect(() => onDirtyChange(isDirty), [isDirty, onDirtyChange]);

  const holders = (domain: string) => providers.filter((other) => other.id !== provider.id && other.domains.some((item) => item.domain === domain));
  const isDefaultElsewhere = (domain: string) => holders(domain).some((other) => other.domains.some((item) => item.domain === domain && item.isDefault));
  const newAlternatives = domains.filter((item) => !provider.domains.some((saved) => saved.domain === item.domain) && holders(item.domain).length > 0);
  const movedDefaults = domains.filter((item) => item.isDefault && isDefaultElsewhere(item.domain));

  const typed = normalize(entry);
  const isDuplicate = domains.some((item) => item.domain === typed);
  const add = () => {
    setDomains([...domains, { domain: typed, isDefault: !isDefaultElsewhere(typed) }]);
    setEntry('');
  };
  const submit = () =>
    save.mutate(
      { domains, alternativesConfirmed: newAlternatives.length > 0, moveDefaults: movedDefaults.length > 0 },
      { onSuccess: () => setIsConfirming(false) },
    );

  return (
    <SectionCard title={t('identityProviders.domains.title')}>
      <Text type="supporting">{t('identityProviders.domains.hint')}</Text>
      {save.error && !isConfirming && <Banner status="error" title={describeError(save.error)} />}
      {domains.length === 0 && <Text type="supporting">{t('identityProviders.domains.empty')}</Text>}
      {domains.map(({ domain, isDefault }) => {
        const others = holders(domain);
        return (
          <HStack key={domain} gap={2} vAlign="center" wrap="wrap">
            <StackItem size="fill">
              <VStack gap={1}>
                <Text type="label" wordBreak="break-word">
                  {domain}
                </Text>
                {others.length > 0 && (
                  <Text type="supporting">{t('identityProviders.domains.others', { names: others.map((other) => other.displayName).join(LIST_SEPARATOR) })}</Text>
                )}
              </VStack>
            </StackItem>
            <CheckboxInput
              label={t('identityProviders.domains.default', { domain })}
              value={isDefault}
              onChange={(checked) => setDomains(domains.map((item) => (item.domain === domain ? { domain, isDefault: checked } : item)))}
            />
            <IconButton
              label={t('identityProviders.domains.remove', { domain })}
              icon={<Icon icon={Icons.close} />}
              variant="ghost"
              onClick={() => setDomains(domains.filter((item) => item.domain !== domain))}
            />
          </HStack>
        );
      })}
      <TextInput
        label={t('identityProviders.domains.addLabel')}
        description={t('identityProviders.domains.addHint')}
        value={entry}
        onChange={setEntry}
        autoComplete="off"
        status={isDuplicate ? { type: 'error', message: t('identityProviders.domains.duplicate') } : undefined}
      />
      <HStack gap={2} wrap="wrap">
        <Button label={t('identityProviders.domains.add')} variant="secondary" isDisabled={typed === '' || isDuplicate} onClick={add} />
        <Button
          label={t('identityProviders.domains.save')}
          variant="primary"
          isDisabled={!isDirty}
          isLoading={save.isPending && !isConfirming}
          onClick={() => (newAlternatives.length + movedDefaults.length > 0 ? setIsConfirming(true) : submit())}
        />
      </HStack>
      {isConfirming && (
        <ConfirmDialog
          title={t('identityProviders.domains.confirmTitle')}
          message={
            newAlternatives.length > 0
              ? t('identityProviders.domains.confirmAlternative', { domains: listNames(newAlternatives) })
              : t('identityProviders.domains.confirmMove', { domains: listNames(movedDefaults) })
          }
          details={
            newAlternatives.length > 0 && movedDefaults.length > 0 ? (
              <Text type="supporting">{t('identityProviders.domains.confirmMove', { domains: listNames(movedDefaults) })}</Text>
            ) : undefined
          }
          confirmLabel={tc('actions.confirm')}
          variant="primary"
          isPending={save.isPending}
          error={save.error}
          onConfirm={submit}
          onCancel={() => setIsConfirming(false)}
        />
      )}
    </SectionCard>
  );
}
