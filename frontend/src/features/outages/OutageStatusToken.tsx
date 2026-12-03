import { Token } from '@astryxdesign/core/Token';
import { useTranslation } from 'react-i18next';

import type { OutageStatus } from './api';

const STATUS_COLORS = { active: 'red', resolved: 'gray' } as const;

export function OutageStatusToken({ status }: { status: OutageStatus }) {
  const { t } = useTranslation('services');
  return <Token size="sm" color={STATUS_COLORS[status]} label={t(`outages.status.${status}`)} />;
}
