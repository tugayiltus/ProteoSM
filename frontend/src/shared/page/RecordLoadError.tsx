/**
 * @input The route of a record page, its load error and its refetch.
 * @output A title that names the failure (also in the breadcrumb), the error, and a link back to the record's list.
 * @position In place of a detail page when its record does not load (not found, no access, server error).
 */
import { Button } from '@astryxdesign/core/Button';
import { Icon } from '@astryxdesign/core/Icon';
import { VStack } from '@astryxdesign/core/VStack';
import { useTranslation } from 'react-i18next';

import { ApiError } from '../api/errors';
import { ErrorState } from '../feedback/States';
import { useBreadcrumbLabel } from '../navigation/breadcrumbLabels';
import { PageHeader } from '../navigation/PageHeader';
import type { RouteId } from '../navigation/routeMeta';
import { useCrumbs } from '../navigation/useCrumbs';
import { Icons } from '../ui/icons';

const HTTP_NOT_FOUND = 404;

/** The title never repeats the URL's record number: an unknown number stays unconfirmed text from the address bar. */
export function RecordLoadError({ routeId, error, onRetry }: { routeId: RouteId; error: unknown; onRetry: () => void }) {
  const { t } = useTranslation();
  const isNotFound = error instanceof ApiError && error.status === HTTP_NOT_FOUND;
  useBreadcrumbLabel(routeId, t(isNotFound ? 'recordError.notFound' : 'recordError.failed'));
  const listHref = useCrumbs().at(-2)?.href;
  return (
    <VStack gap={4}>
      <PageHeader
        actions={listHref !== undefined && <Button label={t('recordError.back')} variant="secondary" href={listHref} icon={<Icon icon={Icons.arrowLeft} />} />}
      />
      <ErrorState error={error} onRetry={onRetry} />
    </VStack>
  );
}
