/**
 * @input Template ids and form values.
 * @output Queries and mutations of change templates.
 * @position Data layer of `/admin/change-templates` (ADR-0055).
 */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { api, unwrap } from '../../../shared/api/client';
import type { components } from '../../../shared/api/schema';
import { useReloadOnConflict } from '../../../shared/api/useReloadOnConflict';
import { changeKeys } from '../../changes/api';

export type ChangeTemplate = components['schemas']['ChangeTemplateItem'];
export type ChangeTemplateDraft = components['schemas']['ChangeTemplateDraft'];
export type ChangePhase = components['schemas']['ChangePhase'];

const templatesKey = ['admin', 'change-templates'] as const;

export function useChangeTemplates() {
  return useQuery({ queryKey: templatesKey, queryFn: () => unwrap(api.GET('/api/v1/admin/change-templates')) });
}

function useTemplateWrite<TInput>(mutationFn: (input: TInput) => Promise<ChangeTemplate>) {
  const queryClient = useQueryClient();
  const reload = useReloadOnConflict(templatesKey);
  return useMutation({
    mutationFn,
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: templatesKey });
      await queryClient.invalidateQueries({ queryKey: changeKeys.templates });
    },
    onError: reload,
  });
}

export const useCreateChangeTemplate = () => useTemplateWrite((body: ChangeTemplateDraft) => unwrap(api.POST('/api/v1/admin/change-templates', { body })));

export const useUpdateChangeTemplate = () =>
  useTemplateWrite(({ id, ...body }: components['schemas']['ChangeTemplateRequest'] & { id: string }) =>
    unwrap(api.PUT('/api/v1/admin/change-templates/{id}', { params: { path: { id } }, body })),
  );
