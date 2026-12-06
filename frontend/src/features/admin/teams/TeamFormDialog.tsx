/**
 * @input The team to edit, or null to create one, and a close callback.
 * @output A form dialog with the name and, when editing, the default intake switch and the escalation contact.
 * @position Opened from the team list.
 */
import { zodResolver } from '@hookform/resolvers/zod';
import { useForm } from 'react-hook-form';
import { useTranslation } from 'react-i18next';
import { z } from 'zod';

import { applyServerErrors, describeError, isHandledByFields } from '../../../shared/api/errorMessage';
import { ERROR_CODES } from '../../../shared/api/errors';
import { FormDialog } from '../../../shared/feedback/FormDialog';
import { FormSelector, FormSwitch, FormTextInput } from '../../../shared/form/formFields';
import { useEscalationContactOptions } from '../shared/referenceOptions';

import { useCreateTeam, useUpdateTeam, type TeamItem } from './api';

/** Mirrors backend Team.NameMaxLength. */
const TEAM_NAME_MAX_LENGTH = 150;

const teamSchema = z.object({
  name: z.string().trim().min(1, ERROR_CODES.required).max(TEAM_NAME_MAX_LENGTH, ERROR_CODES.tooLong),
  isDefaultIntake: z.boolean(),
  escalationUserId: z.string(),
});
type TeamFormValues = z.infer<typeof teamSchema>;

const FORM_FIELDS = ['name'] as const;
const CODE_FIELDS = { [ERROR_CODES.teamNameTaken]: 'name' } as const;

export function TeamFormDialog({ team, onClose }: { team: TeamItem | null; onClose: () => void }) {
  const { t } = useTranslation('admin');
  const { t: tc } = useTranslation();
  const create = useCreateTeam();
  const update = useUpdateTeam();
  const contacts = useEscalationContactOptions({ id: team?.escalationUserId, label: t('settings.inactiveContact', { name: team?.escalationUserName ?? '' }) });
  const mutation = team === null ? create : update;
  const {
    control,
    handleSubmit,
    setError,
    formState: { isDirty },
  } = useForm<TeamFormValues>({
    resolver: zodResolver(teamSchema),
    defaultValues: { name: team?.name ?? '', isDefaultIntake: team?.isDefaultIntake ?? false, escalationUserId: team?.escalationUserId ?? '' },
  });

  const onSubmit = handleSubmit(({ name, isDefaultIntake, escalationUserId }) => {
    const callbacks = { onSuccess: onClose, onError: (error: unknown) => applyServerErrors(error, setError, FORM_FIELDS, CODE_FIELDS) };
    if (team === null) {
      create.mutate(name, callbacks);
    } else {
      update.mutate({ id: team.id, version: team.version, name, isDefaultIntake, escalationUserId: escalationUserId || null }, callbacks);
    }
  });

  const alert = mutation.error && !isHandledByFields(mutation.error, FORM_FIELDS, CODE_FIELDS) ? describeError(mutation.error) : null;

  return (
    <FormDialog
      isDirty={isDirty}
      title={team === null ? t('teams.new') : t('teams.edit')}
      submitLabel={team === null ? tc('actions.create') : tc('actions.save')}
      isPending={mutation.isPending}
      alert={alert}
      onSubmit={(event) => void onSubmit(event)}
      onClose={onClose}
    >
      <FormTextInput control={control} name="name" label={t('teams.fields.name')} autoComplete="off" />
      {team !== null && <FormSwitch control={control} name="isDefaultIntake" label={t('teams.fields.isDefaultIntake')} description={t(team.isDefaultIntake ? 'teams.intakeLocked' : 'teams.intakeHint')} isDisabled={team.isDefaultIntake} />}
      {team !== null && (
        <FormSelector
          control={control}
          name="escalationUserId"
          label={t('teams.fields.escalationUser')}
          description={t('teams.escalationHint')}
          options={contacts}
          placeholder={tc('none')}
          isClearable
        />
      )}
    </FormDialog>
  );
}
