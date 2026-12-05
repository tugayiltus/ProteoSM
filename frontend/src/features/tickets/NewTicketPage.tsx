/**
 * @input The ticket kind: incident or request.
 * @output The new ticket form; files upload after the ticket exists, then the ticket opens.
 * @position `/tickets/new/incident` and `/tickets/new/request`, inside the app shell.
 */
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { Grid } from '@astryxdesign/core/Grid';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { zodResolver } from '@hookform/resolvers/zod';
import { useEffect, useMemo, useState } from 'react';
import { useForm, useWatch } from 'react-hook-form';
import { useTranslation } from 'react-i18next';
import { useLocation, useNavigate, useSearchParams } from 'react-router';
import { z } from 'zod';

import { applyServerErrors, describeError, isHandledByFields } from '../../shared/api/errorMessage';
import { ApiError, ERROR_CODES } from '../../shared/api/errors';
import { FormAlert } from '../../shared/feedback/FormAlert';
import { UnsavedChangesGuard } from '../../shared/feedback/UnsavedChangesGuard';
import { FormSelector, FormTextArea, FormTextInput } from '../../shared/form/formFields';
import { PageHeader } from '../../shared/navigation/PageHeader';
import { ROUTE_META } from '../../shared/navigation/routeMeta';
import { ROUTES, SCANNED_ASSET_PARAM, ticketPath } from '../../shared/routes';
import { Icons } from '../../shared/ui/icons';
import { useMyAssets, useReferenceLocations, useScannedAsset } from '../assets/api';

import { useAddComment, useCreateTicket, useReferenceCategories, useReferenceRequestTypes, useReferenceServiceOptions, type TicketKind } from './api';
import { AttachmentInput } from './AttachmentInput';
import { describeCommentError as describeUploadError } from './commentErrors';
import type { TicketDetailState } from './TicketDetailPage';

/** Mirror backend Ticket.SubjectMaxLength / DescriptionMaxLength. */
const SUBJECT_MAX_LENGTH = 200;
const DESCRIPTION_MAX_LENGTH = 4000;
const NO_SELECTION = '';
/** Readable width for a long form. */
const FORM_MAX_WIDTH = 880;
/** Paired fields sit side by side from this width. */
const FIELD_COLUMNS = { minWidth: 280 } as const;
const DESCRIPTION_ROWS = 6;

/** What moves to the other ticket kind: subject, description, location and category (when valid there). Request type and device are kind specific; files are not kept. */
interface KindSwitchState {
  switched: true;
  subject: string;
  description: string;
  locationId: string;
  categoryId: string;
  filesDropped: boolean;
}

const isKindSwitchState = (value: unknown): value is KindSwitchState => typeof value === 'object' && value !== null && (value as { switched?: unknown }).switched === true;

const ticketSchema = z.object({
  subject: z.string().trim().min(1, ERROR_CODES.required).max(SUBJECT_MAX_LENGTH, ERROR_CODES.tooLong),
  description: z.string().trim().min(1, ERROR_CODES.required).max(DESCRIPTION_MAX_LENGTH, ERROR_CODES.tooLong),
  categoryId: z.string(),
  locationId: z.string(),
  requestTypeId: z.string(),
  assetId: z.string(),
  serviceOptionId: z.string(),
});
const requestSchema = ticketSchema.extend({ requestTypeId: z.string().min(1, ERROR_CODES.required) });

type TicketFormValues = z.infer<typeof ticketSchema>;

const FORM_FIELDS = ['subject', 'description', 'categoryId', 'locationId', 'requestTypeId'] as const;
const CODE_FIELDS = { [ERROR_CODES.referenceInactive]: 'categoryId' } as const;

/** A scan link to an asset that does not exist; other failures are not called "not found". */
const HTTP_NOT_FOUND = 404;

const nullIfEmpty = (value: string) => (value === NO_SELECTION ? null : value);

export function NewTicketPage({ kind }: { kind: TicketKind }) {
  const { t } = useTranslation('tickets');
  const navigate = useNavigate();
  const categories = useReferenceCategories(kind);
  const locations = useReferenceLocations();
  const requestTypes = useReferenceRequestTypes();
  const serviceOptions = useReferenceServiceOptions(kind === 'request');
  const myAssets = useMyAssets(kind === 'incident');
  const [params] = useSearchParams();
  const scannedId = kind === 'incident' ? params.get(SCANNED_ASSET_PARAM) : null;
  const scanned = useScannedAsset(scannedId);
  // A scanned device is chosen only when it can be reported; otherwise the form starts without a device.
  const scannedChoice = scanned.data?.canReport === true ? scanned.data : undefined;
  const location = useLocation();
  const carried = isKindSwitchState(location.state) ? location.state : null;
  const create = useCreateTicket();
  const upload = useAddComment();
  const [files, setFiles] = useState<File[]>([]);
  const isRequest = kind === 'request';

  const {
    control,
    handleSubmit,
    setError,
    setValue,
    getValues,
    formState: { isDirty },
  } = useForm<TicketFormValues>({
    resolver: zodResolver(isRequest ? requestSchema : ticketSchema),
    defaultValues: { subject: carried?.subject ?? '', description: carried?.description ?? '', categoryId: carried?.categoryId ?? NO_SELECTION, locationId: carried?.locationId ?? NO_SELECTION, requestTypeId: NO_SELECTION, assetId: NO_SELECTION, serviceOptionId: NO_SELECTION },
  });
  const hasChanges = isDirty || files.length > 0 || carried !== null;
  const requestTypeId = useWatch({ control, name: 'requestTypeId' });
  const needsApproval = requestTypes.data?.some((r) => r.id === requestTypeId && r.requiresApproval) ?? false;
  const serviceOptionId = useWatch({ control, name: 'serviceOptionId' });
  const chosenOption = serviceOptions.data?.find((o) => o.id === serviceOptionId);

  const categoryOptions = useMemo(() => (categories.data ?? []).map((c) => ({ value: c.id, label: c.path })), [categories.data]);
  const locationOptions = useMemo(() => (locations.data ?? []).map((l) => ({ value: l.id, label: l.path })), [locations.data]);
  const assetOptions = useMemo(() => {
    const own = (myAssets.data ?? []).map((a) => ({ value: a.id, label: `${a.assetTag} · ${a.brand} ${a.model}` }));
    return scannedChoice === undefined || own.some((o) => o.value === scannedChoice.id)
      ? own
      : [{ value: scannedChoice.id, label: `${scannedChoice.assetTag} · ${scannedChoice.brand} ${scannedChoice.model}` }, ...own];
  }, [myAssets.data, scannedChoice]);
  const scanProblem = scanned.isError
    ? t(scanned.error instanceof ApiError && scanned.error.status === HTTP_NOT_FOUND ? 'new.assetNotFound' : 'new.assetLoadFailed')
    : scanned.data?.canReport === false
      ? t('new.assetNotReportable')
      : null;
  const scannedChoiceId = scannedChoice?.id;
  // Synchronizes the form with the scanned-device query: only a device that can be reported is chosen.
  useEffect(() => {
    if (scannedChoiceId !== undefined) {
      setValue('assetId', scannedChoiceId);
    }
  }, [scannedChoiceId, setValue]);
  const categoryData = categories.data;
  const categoryDropped = carried !== null && carried.categoryId !== NO_SELECTION && categoryData !== undefined && !categoryData.some((c) => c.id === carried.categoryId);
  // Synchronizes the carried category with the reference list of this kind: a category the new kind does not offer is cleared.
  useEffect(() => {
    if (categoryDropped) {
      setValue('categoryId', NO_SELECTION);
    }
  }, [categoryDropped, setValue]);
  const typeOptions = useMemo(() => (requestTypes.data ?? []).map((r) => ({ value: r.id, label: r.name })), [requestTypes.data]);
  const optionChoices = useMemo(() => (serviceOptions.data ?? []).map((o) => ({ value: o.id, label: o.title })), [serviceOptions.data]);
  const chooseServiceOption = (id: string) => {
    const option = serviceOptions.data?.find((o) => o.id === id);
    if (option !== undefined) {
      setValue('requestTypeId', option.requestTypeId, { shouldDirty: true, shouldValidate: true });
    }
  };
  const chooseRequestType = (id: string) => {
    if (chosenOption !== undefined && chosenOption.requestTypeId !== id) {
      setValue('serviceOptionId', NO_SELECTION, { shouldDirty: true });
    }
  };

  const switchKind = () => {
    const { subject, description, locationId, categoryId } = getValues();
    const state: KindSwitchState = { switched: true, subject, description, locationId, categoryId, filesDropped: files.length > 0 };
    void navigate(isRequest ? ROUTES.newIncident : ROUTES.newRequest, { state });
  };

  const onSubmit = handleSubmit((values) => {
    create.mutate(
      {
        kind,
        subject: values.subject,
        description: values.description,
        categoryId: nullIfEmpty(values.categoryId),
        locationId: nullIfEmpty(values.locationId),
        requestTypeId: isRequest ? values.requestTypeId : null,
        assetId: isRequest ? null : nullIfEmpty(values.assetId),
        serviceOptionId: isRequest ? nullIfEmpty(values.serviceOptionId) : null,
      },
      {
        onError: (error) => {
          if (error instanceof ApiError && error.code === ERROR_CODES.serviceOptionInactive) {
            setValue('serviceOptionId', NO_SELECTION);
            void serviceOptions.refetch();
            return;
          }
          applyServerErrors(error, setError, FORM_FIELDS, CODE_FIELDS);
        },
        onSuccess: (ticket) => {
          const open = (state?: TicketDetailState) => void navigate(ticketPath(ticket.number), { state: { ...state, created: true } });
          if (files.length === 0) {
            open();
            return;
          }
          upload.mutate(
            { number: ticket.number, body: '', visibility: 'public', files },
            // The ticket exists: open it with the error instead of staying here, where "Gönder" would create a duplicate.
            { onSuccess: () => open(), onError: (error) => open({ uploadError: t('new.filesFailed', { message: describeUploadError(error) }) }) },
          );
        },
      },
    );
  });

  const alert = create.error && !isHandledByFields(create.error, FORM_FIELDS, CODE_FIELDS) ? describeError(create.error) : null;

  return (
    <VStack gap={4}>
      <PageHeader icon={ROUTE_META.myTickets.icon} titleOverride={isRequest ? t('new.requestTitle') : t('new.incidentTitle')} />
      <UnsavedChangesGuard isDirty={hasChanges} when={({ nextLocation }) => hasChanges && (nextLocation.state as TicketDetailState | null)?.created !== true && !isKindSwitchState(nextLocation.state)} />
      <Card padding={6} maxWidth={FORM_MAX_WIDTH}>
        <form noValidate onSubmit={(event) => void onSubmit(event)}>
          <VStack gap={5}>
            <Text type="supporting">{isRequest ? t('new.requestIntro') : t('new.incidentIntro')}</Text>
            <FormAlert message={alert} />
            {carried?.filesDropped === true && <Banner status="info" title={t('new.filesDropped')} />}
            {categoryDropped && <Banner status="info" title={t('new.categoryDropped')} />}
            {scanProblem !== null && <Banner status="warning" title={scanProblem} />}
            {isRequest && (
              <VStack gap={3}>
                {optionChoices.length > 0 && (
                  <FormSelector
                    control={control}
                    name="serviceOptionId"
                    label={t('new.serviceOption')}
                    options={optionChoices}
                    placeholder={t('new.serviceOptionOther')}
                    description={chosenOption?.summary ?? undefined}
                    onValueChange={chooseServiceOption}
                    isClearable
                  />
                )}
                <FormSelector control={control} name="requestTypeId" label={t('new.requestType')} options={typeOptions} placeholder={t('new.selectRequestType')} onValueChange={chooseRequestType} isRequired />
                {needsApproval && <Banner status="warning" title={t('new.approvalHint')} />}
              </VStack>
            )}
            <FormTextInput control={control} name="subject" label={t('new.subject')} autoComplete="off" isRequired />
            <FormTextArea control={control} name="description" label={t('new.description')} rows={DESCRIPTION_ROWS} description={isRequest ? undefined : t('new.incidentDescriptionHint')} isRequired />
            <Grid columns={FIELD_COLUMNS} gap={4}>
              <FormSelector control={control} name="categoryId" label={t('new.category')} options={categoryOptions} placeholder={t('fields.select')} isClearable />
              {!isRequest && (
                <FormSelector control={control} name="assetId" label={t('new.asset')} options={assetOptions} placeholder={t('new.noAsset')} description={t('new.assetHint')} isClearable />
              )}
              <FormSelector control={control} name="locationId" label={t('new.location')} options={locationOptions} placeholder={t('fields.select')} isClearable />
            </Grid>
            <AttachmentInput label={t('new.files')} hint={t('new.filesHint')} files={files} onChange={setFiles} />
            <HStack hAlign="between" vAlign="center" wrap="wrap" gap={2}>
              <Button type="button" variant="ghost" label={isRequest ? t('new.switchToIncident') : t('new.switchToRequest')} onClick={switchKind} />
              <Button type="submit" label={isRequest ? t('new.submitRequest') : t('new.submitIncident')} variant="primary" icon={<Icon icon={isRequest ? Icons.plus : Icons.warning} />} isLoading={create.isPending || upload.isPending} />
            </HStack>
          </VStack>
        </form>
      </Card>
    </VStack>
  );
}

export function NewIncidentPage() {
  return <NewTicketPage kind="incident" />;
}

export function NewRequestPage() {
  return <NewTicketPage kind="request" />;
}
