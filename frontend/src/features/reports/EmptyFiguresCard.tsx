/**
 * @input The report figures that have no data, and the current filter.
 * @output One card that names the period once and lists the figures without data.
 * @position Report pages, after the figure cards.
 */
import { Card } from '@astryxdesign/core/Card';
import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';

import type { ReportFigure } from './api';
import { metricLabel } from './formatMetric';
import { companyToday, periodText } from './period';
import type { ReportFilterValues } from './useReportFilter';

export interface EmptyFiguresCardProps {
  figures: readonly ReportFigure[];
  filter: ReportFilterValues;
}

/** One card for all figures without data, so a quiet period does not fill the page with empty cards. */
export function EmptyFiguresCard({ figures, filter }: EmptyFiguresCardProps) {
  const { t } = useTranslation('reports');
  const period = periodText(filter, companyToday());
  const titleId = useId();

  return (
    <Card padding={5}>
      <article aria-labelledby={titleId}>
        <VStack gap={2}>
          <Heading level={2} id={titleId}>
            {t('figure.emptyGroup')}
          </Heading>
          <Text type="supporting">{period === null ? t('figure.empty') : t('figure.emptyForPeriod', { period })}</Text>
          <List density="compact" aria-label={t('figure.emptyGroup')}>
            {figures.map((figure) => (
              <ListItem key={figure.metric} label={metricLabel(figure.metric)} />
            ))}
          </List>
        </VStack>
      </article>
    </Card>
  );
}
