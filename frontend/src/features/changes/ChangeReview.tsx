/**
 * @input A closed change with its review.
 * @output The review card: result, unplanned events and follow-up actions, each with its task link when one exists.
 * @position Change detail page, main column. Changes closed before the review existed show nothing.
 */
import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList } from '@astryxdesign/core/MetadataList';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';

import { linkState } from '../../shared/navigation/returnTo';
import { StateLink } from '../../shared/navigation/StateLink';
import { SectionCard } from '../../shared/page/SectionCard';
import { taskPath } from '../../shared/routes';

import type { ChangeDetail } from './api';
import { Field } from './Field';

export function ChangeReview({ change }: { change: ChangeDetail }) {
  const { t } = useTranslation('changes');
  const location = useLocation();
  const review = change.review;
  if (review === null) {
    return null;
  }

  return (
    <SectionCard title={t('review.title')}>
      <VStack gap={3}>
        <MetadataList label={{ position: 'top' }}>
          <Field label={t('review.result')} value={t(`results.${review.result}`)} />
          {review.unplannedEvents && <Field label={t('review.unplannedEvents')} value={review.unplannedEvents} />}
        </MetadataList>
        {review.followUps.length === 0 ? (
          <Text type="supporting">{t('review.none')}</Text>
        ) : (
          <List hasDividers density="compact" aria-label={t('review.followUps')}>
            {review.followUps.map((item, index) => (
              <ListItem
                key={index}
                label={item.text}
                endContent={
                  item.taskNumber == null ? undefined : (
                    <StateLink href={taskPath(item.taskNumber)} state={linkState(location)}>
                      {item.taskNumber}
                    </StateLink>
                  )
                }
              />
            ))}
          </List>
        )}
      </VStack>
    </SectionCard>
  );
}
