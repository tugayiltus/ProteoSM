import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { api, unwrap } from '../../shared/api/client';
import type { components } from '../../shared/api/schema';
import { useReloadOnConflict } from '../../shared/api/useReloadOnConflict';
import { ticketKeys } from '../tickets/api';

type Schemas = components['schemas'];
export type OutageDetail = Schemas['OutageDetail'];
export type OutageListItem = Schemas['OutageListItem'];
export type OutageStatus = Schemas['OutageStatus'];
export type TicketOutageItem = Schemas['TicketOutageItem'];

export const ACTIVE_STATUS: OutageStatus = 'active';

export const outageKeys = {
  all: ['outages'],
  list: (status: OutageStatus | undefined, serviceId: string | undefined) => ['outages', 'list', status ?? null, serviceId ?? null],
  detail: (id: string) => ['outages', 'detail', id],
  /** Under `all`, so every outage write refreshes the incident card too. */
  ofTicket: (ticketNumber: string) => ['outages', 'of-ticket', ticketNumber],
} as const;

/** The fields the declare and edit forms send. */
export interface OutageFields {
  coordinatorId: string | null;
  locationId: string | null;
  internalNote: string | null;
  publicText: string | null;
}

export function useOutages(status: OutageStatus | undefined, serviceId?: string, enabled = true) {
  return useQuery({
    enabled,
    queryKey: outageKeys.list(status, serviceId),
    queryFn: () => unwrap(api.GET('/api/v1/outages', { params: { query: { status, serviceId } } })),
  });
}

export function useOutage(id: string) {
  return useQuery({ queryKey: outageKeys.detail(id), queryFn: () => unwrap(api.GET('/api/v1/outages/{id}', { params: { path: { id } } })) });
}

export function useTicketOutage(ticketNumber: string, enabled: boolean) {
  return useQuery({
    enabled,
    queryKey: outageKeys.ofTicket(ticketNumber),
    queryFn: async (): Promise<TicketOutageItem | null> =>
      (await unwrap(api.GET('/api/v1/tickets/{number}/outage', { params: { path: { number: ticketNumber } } }))) ?? null,
  });
}

/** Stores the returned detail and refreshes lists, incident cards and ticket histories (a link writes a ticket event). */
function useStoreOutage() {
  const queryClient = useQueryClient();
  return (outage: OutageDetail) => {
    queryClient.setQueryData(outageKeys.detail(outage.id), outage);
    void queryClient.invalidateQueries({ queryKey: outageKeys.all });
    void queryClient.invalidateQueries({ queryKey: ticketKeys.all });
  };
}

export function useDeclareOutage() {
  const store = useStoreOutage();
  return useMutation({
    mutationFn: (body: OutageFields & { serviceId: string; ticketNumber: string | null }) => unwrap(api.POST('/api/v1/outages', { body })),
    onSuccess: store,
  });
}

export function useEditOutage(id: string, version: number) {
  const store = useStoreOutage();
  const reload = useReloadOnConflict(outageKeys.all);
  return useMutation({
    mutationFn: (fields: OutageFields & { coordinatorId: string }) =>
      unwrap(api.PUT('/api/v1/outages/{id}', { params: { path: { id } }, body: { version, ...fields } })),
    onSuccess: store,
    onError: reload,
  });
}

export function useAddOutageUpdate(id: string) {
  const store = useStoreOutage();
  return useMutation({
    mutationFn: (text: string) => unwrap(api.POST('/api/v1/outages/{id}/updates', { params: { path: { id } }, body: { text } })),
    onSuccess: store,
  });
}

export function useLinkOutageTicket(id: string) {
  const store = useStoreOutage();
  return useMutation({
    mutationFn: (ticketNumber: string) => unwrap(api.POST('/api/v1/outages/{id}/tickets', { params: { path: { id } }, body: { ticketNumber } })),
    onSuccess: store,
  });
}

export function useUnlinkOutageTicket(id: string) {
  const store = useStoreOutage();
  return useMutation({
    mutationFn: (ticketNumber: string) =>
      unwrap(api.DELETE('/api/v1/outages/{id}/tickets/{ticketNumber}', { params: { path: { id, ticketNumber } } })),
    onSuccess: store,
  });
}

export function useEndOutage(id: string, version: number) {
  const store = useStoreOutage();
  const reload = useReloadOnConflict(outageKeys.all);
  return useMutation({
    mutationFn: () => unwrap(api.POST('/api/v1/outages/{id}/end', { params: { path: { id } }, body: { version } })),
    onSuccess: store,
    onError: reload,
  });
}
