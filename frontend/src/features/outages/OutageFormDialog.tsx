/**
 * @input A service to declare an outage on (optionally from an incident), or an outage to edit; saved and close callbacks.
 * @output A dialog with coordinator, affected location, internal note and the public text for employees.
 * @position Service detail and incident outage cards ("Kesinti ilan et"), outage detail ("Düzenle").
 */
import { Text } from '@astryxdesign/core/Text';
import { zodResolver } from '@hookform/resolvers/zod';
import { useMemo, useState } from 'react';
import { useForm } from 'react-hook-form';
import { useTranslation } from 'react-i18next';
import { z } from 'zod';

import { describeError } from '../../shared/api/errorMessage';
import { ERROR_CODES } from '../../shared/api/errors';
import { FormDialog } from '../../shared/feedback/FormDialog';
import { FormSelector, FormTextArea } from '../../shared/form/formFields';
import { useReferenceLocations } from '../assets/api';
import { useSession } from '../auth/session';
import { useCloseOnConflict } from '../changes/useCloseOnConflict';
import { useReferenceTeams } from '../tickets/api';

import { useDeclareOutage, useEditOutage, type OutageDetail } from './api';

/** Mirror backend Outage.NoteMaxLength / PublicTextMaxLength. */
const NOTE_MAX_LENGTH = 2000;
const PUBLIC_TEXT_MAX_LENGTH = 1000;
const NAME_SEPARATOR = ' ';

const schema = z.object({
  coordinatorId: z.string().min(1, ERROR_CODES.required),
  locationId: z.string(),
  internalNote: z.string().trim().max(NOTE_MAX_LENGTH, ERROR_CODES.tooLong),
  publicText: z.string().trim().max(PUBLIC_TEXT_MAX_LENGTH, ERROR_CODES.tooLong),
});
type Values = z.infer<typeof schema>;

const orNull = (value: string) => (value.trim() === '' ? null : value.trim());

interface Option {
  value: string;
  label: string;
}

/**
 * Coordinator options: members of every team, the signed-in user and the current coordinator.
 * The server accepts active IT staff and admins only.
 */
function useCoordinatorOptions(current: Option | null): Option[] {
  const me = useSession();
  const teams = useReferenceTeams(true);
  return useMemo(() => {
    const byId = new Map<string, string>();
    for (const team of teams.data ?? []) {
      for (const member of team.members) {
        byId.set(member.id, member.fullName);
      }
    }
    byId.set(me.id, `${me.firstName}${NAME_SEPARATOR}${me.lastName}`);
    if (current !== null) {
      byId.set(current.value, current.label);
    }
    return [...byId].map(([value, label]) => ({ value, label })).sort((a, b) => a.label.localeCompare(b.label));
  }, [teams.data, me.id, me.firstName, me.lastName, current]);
}

interface OutageFormDialogProps {
  /** Declare mode: the service, and the incident the outage starts from. */
  service?: { id: string; name: string };
  ticketNumber?: string;
  /** Edit mode. */
  outage?: OutageDetail;
  onSaved: (outage: OutageDetail) => void;
  onClose: () => void;
}

export function OutageFormDialog({ service, ticketNumber, outage, onSaved, onClose }: OutageFormDialogProps) {
  const { t } = useTranslation('services');
  const me = useSession();
  const locations = useReferenceLocations();
  const declare = useDeclareOutage();
  // The version seen when the dialog opened; a background refetch must not skip the conflict check.
  const [openedVersion] = useState(outage?.version ?? 0);
  const edit = useEditOutage(outage?.id ?? '', openedVersion);
  const closeOnConflict = useCloseOnConflict(onClose);
  const current = useMemo(() => (outage === undefined ? null : { value: outage.coordinatorId, label: outage.coordinatorName }), [outage]);
  const coordinatorOptions = useCoordinatorOptions(current);
  const locationOptions = (locations.data ?? []).map((l) => ({ value: l.id, label: l.path }));
  const { control, handleSubmit, formState } = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: {
      coordinatorId: outage?.coordinatorId ?? me.id,
      locationId: outage?.locationId ?? '',
      internalNote: outage?.internalNote ?? '',
      publicText: outage?.publicText ?? '',
    },
  });
  const mutation = outage === undefined ? declare : edit;
  const onSubmit = handleSubmit((v) => {
    const fields = { coordinatorId: v.coordinatorId, locationId: orNull(v.locationId), internalNote: orNull(v.internalNote), publicText: orNull(v.publicText) };
    if (outage === undefined) {
      declare.mutate({ ...fields, serviceId: service?.id ?? '', ticketNumber: ticketNumber ?? null }, { onSuccess: onSaved });
      return;
    }

    edit.mutate(fields, { onSuccess: onSaved, onError: closeOnConflict });
  });
  const serviceName = outage?.serviceName ?? service?.name ?? '';
  return (
    <FormDialog
      title={outage === undefined ? t('outages.form.declareTitle') : t('outages.form.editTitle')}
      submitLabel={outage === undefined ? t('outages.form.submitDeclare') : t('outages.form.submitEdit')}
      isPending={mutation.isPending}
      alert={mutation.error ? describeError(mutation.error) : null}
      onSubmit={(event) => void onSubmit(event)}
      onClose={onClose}
      isDirty={formState.isDirty}
    >
      <Text type="label">{`${t('outages.form.service')}: ${serviceName}`}</Text>
      {ticketNumber !== undefined && <Text type="supporting">{t('outages.form.fromTicket', { number: ticketNumber })}</Text>}
      <FormSelector control={control} name="coordinatorId" label={t('outages.form.coordinator')} options={coordinatorOptions} />
      <FormSelector control={control} name="locationId" label={t('outages.form.location')} placeholder={t('outages.allLocations')} options={locationOptions} isClearable />
      <FormTextArea control={control} name="internalNote" label={t('outages.form.internalNote')} />
      <FormTextArea control={control} name="publicText" label={t('outages.form.publicText')} />
    </FormDialog>
  );
}
