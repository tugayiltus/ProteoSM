/**
 * @input A provider.
 * @output Its state token: "Açık", "Kapalı" or "Test edilmedi".
 * @position Provider list and provider page.
 */
import { Token } from '@astryxdesign/core/Token';
import { useTranslation } from 'react-i18next';

import { canEnable, type AuthProvider } from './api';

const COLORS = { enabled: 'green', disabled: 'gray', untested: 'orange' } as const;

export function ProviderStatus({ provider }: { provider: AuthProvider }) {
  const { t } = useTranslation('admin');
  const status = provider.isEnabled ? 'enabled' : canEnable(provider) ? 'disabled' : 'untested';
  return <Token size="sm" color={COLORS[status]} label={t(`identityProviders.status.${status}`)} />;
}
