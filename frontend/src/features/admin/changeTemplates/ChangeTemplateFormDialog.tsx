/**
 * @input A template to edit, or null for a new one, and a close callback.
 * @output The template form: name, owner team, risk, impact, service, plans, phase tasks and, on edit, the active switch.
 * @position `/admin/change-templates` (ADR-0055).
 */
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { zodResolver } from '@hookform/resolvers/zod';
import { useFieldArray, useForm, type Control } from 'react-hook-form';
import { useTranslation } from 'react-i18next';
import { z } from 'zod';

import { applyServerErrors, describeError, isHandledByFields } from '../../../shared/api/errorMessage';
import { ERROR_CODES } from '../../../shared/api/errors';
import { FormDialog } from '../../../shared/feedback/FormDialog';
import { FormSelector, FormSwitch, FormTextArea, FormTextInput } from '../../../shared/form/formFields';
import { LEVELS, type Level } from '../../changes/api';
import { useCloseOnConflict } from '../../changes/useCloseOnConflict';
import { useActiveServiceOptions } from '../../services/serviceApi';
import { useReferenceTeams } from '../../tickets/api';

import { useCreateChangeTemplate, useUpdateChangeTemplate, type ChangePhase, type ChangeTemplate, type ChangeTemplateDraft } from './api';

/** Mirror backend ChangeTemplate.NameMaxLength / MaxTasks, WorkTask.TitleMaxLength, ChangeRequest.TextMaxLength. */
const NAME_MAX_LENGTH = 150;
const MAX_TASKS = 20;
const TASK_TITLE_MAX_LENGTH = 200;
const TEXT_MAX_LENGTH = 4000;
const PHASES: readonly ChangePhase[] = ['preparation', 'implementation', 'verification', 'backout'];
const DEFAULT_LEVEL: Level = 'medium';
const DEFAULT_PHASE: ChangePhase = 'implementation';
const DIALOG_WIDTH = 640;

const text = z.string().trim().max(TEXT_MAX_LENGTH, ERROR_CODES.tooLong);
const schema = z.object({
  name: z.string().trim().min(1, ERROR_CODES.required).max(NAME_MAX_LENGTH, ERROR_CODES.tooLong),
  ownerTeamId: z.string(),
  risk: z.string().min(1, ERROR_CODES.required),
  impact: z.string().min(1, ERROR_CODES.required),
  serviceId: z.string(),
  implementationPlan: text,
  verificationPlan: text,
  backoutPlan: text,
  tasks: z
    .array(z.object({ phase: z.string().min(1, ERROR_CODES.required), title: z.string().trim().min(1, ERROR_CODES.required).max(TASK_TITLE_MAX_LENGTH, ERROR_CODES.tooLong) }))
    .max(MAX_TASKS),
  isActive: z.boolean(),
});
type FormValues = z.infer<typeof schema>;
const FORM_FIELDS = ['name'] as const;
const CODE_FIELDS = { [ERROR_CODES.changeTemplateNameTaken]: 'name' } as const;

const orNull = (value: string) => (value.trim() === '' ? null : value.trim());

function TaskFields({ control }: { control: Control<FormValues> }) {
  const { t } = useTranslation('admin');
  const { t: tchanges } = useTranslation('changes');
  const { fields, append, remove } = useFieldArray({ control, name: 'tasks' });
  const phaseOptions = PHASES.map((value) => ({ value, label: tchanges(`phases.${value}`) }));
  return (
    <VStack gap={2}>
      <Text type="label">{t('changeTemplates.fields.tasks')}</Text>
      {fields.length === 0 && <Text type="supporting">{t('changeTemplates.noTasks')}</Text>}
      {fields.map((field, index) => (
        <HStack key={field.id} gap={2} vAlign="end">
          <FormSelector control={control} name={`tasks.${index}.phase`} label={t('changeTemplates.fields.phase')} options={phaseOptions} />
          <FormTextInput control={control} name={`tasks.${index}.title`} label={t('changeTemplates.fields.taskTitle', { index: index + 1 })} autoComplete="off" />
          <Button label={t('changeTemplates.removeTask')} variant="ghost" size="sm" onClick={() => remove(index)} />
        </HStack>
      ))}
      <HStack>
        <Button
          label={t('changeTemplates.addTask')}
          variant="secondary"
          size="sm"
          isDisabled={fields.length >= MAX_TASKS}
          onClick={() => append({ phase: DEFAULT_PHASE, title: '' })}
        />
      </HStack>
    </VStack>
  );
}

export function ChangeTemplateFormDialog({ template, onClose }: { template: ChangeTemplate | null; onClose: () => void }) {
  const { t } = useTranslation('admin');
  const { t: tc } = useTranslation();
  const { t: tchanges } = useTranslation('changes');
  const teams = useReferenceTeams(true);
  const services = useActiveServiceOptions(true);
  const create = useCreateChangeTemplate();
  const update = useUpdateChangeTemplate();
  const mutation = template === null ? create : update;
  const closeOnConflict = useCloseOnConflict(onClose);
  const {
    control,
    handleSubmit,
    setError,
    formState: { isDirty },
  } = useForm<FormValues>({
    resolver: zodResolver(schema),
    defaultValues: {
      name: template?.name ?? '',
      ownerTeamId: template?.ownerTeamId ?? '',
      risk: template?.risk ?? DEFAULT_LEVEL,
      impact: template?.impact ?? DEFAULT_LEVEL,
      serviceId: template?.serviceId ?? '',
      implementationPlan: template?.implementationPlan ?? '',
      verificationPlan: template?.verificationPlan ?? '',
      backoutPlan: template?.backoutPlan ?? '',
      tasks: template?.tasks.map((task) => ({ phase: task.phase, title: task.title })) ?? [],
      isActive: template?.isActive ?? true,
    },
  });
  const onSubmit = handleSubmit((v) => {
    const draft: ChangeTemplateDraft = {
      name: v.name.trim(),
      ownerTeamId: orNull(v.ownerTeamId),
      risk: v.risk as Level,
      impact: v.impact as Level,
      serviceId: orNull(v.serviceId),
      implementationPlan: orNull(v.implementationPlan),
      verificationPlan: orNull(v.verificationPlan),
      backoutPlan: orNull(v.backoutPlan),
      tasks: v.tasks.map((task) => ({ phase: task.phase as ChangePhase, title: task.title.trim() })),
    };
    const onError = (error: unknown) => {
      closeOnConflict(error);
      applyServerErrors(error, setError, FORM_FIELDS, CODE_FIELDS);
    };
    if (template === null) {
      create.mutate(draft, { onSuccess: onClose, onError });
    } else {
      update.mutate({ id: template.id, version: template.version, draft, isActive: v.isActive }, { onSuccess: onClose, onError });
    }
  });
  const alert = mutation.error && !isHandledByFields(mutation.error, FORM_FIELDS, CODE_FIELDS) ? describeError(mutation.error) : null;
  const levelOptions = LEVELS.map((value) => ({ value, label: tchanges(`levels.${value}`) }));
  return (
    <FormDialog
      isDirty={isDirty}
      title={template === null ? t('changeTemplates.new') : t('changeTemplates.edit')}
      submitLabel={template === null ? tc('actions.create') : tc('actions.save')}
      isPending={mutation.isPending}
      alert={alert}
      onSubmit={(event) => void onSubmit(event)}
      onClose={onClose}
      width={DIALOG_WIDTH}
    >
      <FormTextInput control={control} name="name" label={t('changeTemplates.fields.name')} autoComplete="off" isRequired />
      <FormSelector
        control={control}
        name="ownerTeamId"
        label={t('changeTemplates.fields.ownerTeam')}
        placeholder={tc('none')}
        isClearable
        options={(teams.data ?? []).map((team) => ({ value: team.id, label: team.name }))}
      />
      <FormSelector control={control} name="risk" label={t('changeTemplates.fields.risk')} options={levelOptions} isRequired />
      <FormSelector control={control} name="impact" label={t('changeTemplates.fields.impact')} options={levelOptions} isRequired />
      <FormSelector control={control} name="serviceId" label={t('changeTemplates.fields.service')} placeholder={tc('none')} isClearable options={services} />
      <FormTextArea control={control} name="implementationPlan" label={t('changeTemplates.fields.implementationPlan')} />
      <FormTextArea control={control} name="verificationPlan" label={t('changeTemplates.fields.verificationPlan')} />
      <FormTextArea control={control} name="backoutPlan" label={t('changeTemplates.fields.backoutPlan')} />
      <TaskFields control={control} />
      {template !== null && <FormSwitch control={control} name="isActive" label={t('changeTemplates.fields.isActive')} />}
    </FormDialog>
  );
}
