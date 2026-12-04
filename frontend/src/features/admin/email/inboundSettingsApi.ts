/**
 * @input Nothing; talks to `/api/v1/admin/inbound-mail-settings`.
 * @output Hooks to read and save the shared mailbox settings, test the connection and switch the reader on or off.
 * @position The admin "Gelen posta ayarları" page (ADR-0056).
 */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { api, unwrap } from '../../../shared/api/client';
import type { components } from '../../../shared/api/schema';

export type InboundMailSettings = components['schemas']['InboundMailSettingsDto'];
export type InboundMailSettingsInput = components['schemas']['UpdateInboundMailSettingsRequest'];

const SETTINGS_KEY = ['admin', 'inbound-mail-settings'] as const;

/** The form keeps the version it was read with; only a conflict reloads the settings while it is open. */
export function useInboundMailSettings() {
  return useQuery({
    queryKey: SETTINGS_KEY,
    queryFn: () => unwrap(api.GET('/api/v1/admin/inbound-mail-settings')),
    gcTime: 0,
    refetchOnReconnect: false,
  });
}

function useSettingsMutation<TInput>(send: (input: TInput) => Promise<InboundMailSettings>) {
  const queryClient = useQueryClient();
  return useMutation({ mutationFn: send, onSuccess: (settings) => queryClient.setQueryData(SETTINGS_KEY, settings) });
}

/** A change of server, port, user or folder needs a new passing test before the reader runs again. */
export const useSaveInboundMailSettings = () =>
  useSettingsMutation((input: InboundMailSettingsInput) => unwrap(api.PUT('/api/v1/admin/inbound-mail-settings', { body: input })));

export const useEnableInboundMail = () =>
  useSettingsMutation((input: { version: number }) => unwrap(api.POST('/api/v1/admin/inbound-mail-settings/enable', { body: input })));

export const useDisableInboundMail = () =>
  useSettingsMutation((input: { version: number }) => unwrap(api.POST('/api/v1/admin/inbound-mail-settings/disable', { body: input })));

/** A test records its result on the server, so the settings are read again. */
export function useTestInboundMailSettings() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => unwrap(api.POST('/api/v1/admin/inbound-mail-settings/test')),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: SETTINGS_KEY }),
  });
}
