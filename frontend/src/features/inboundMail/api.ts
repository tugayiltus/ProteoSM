/**
 * @input Nothing; talks to `/api/v1/inbound-mail`.
 * @output Hooks to list and read the inbound mail review queue, add a message to a ticket and discard one.
 * @position The "Gelen e-postalar" pages (ADR-0056).
 */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { api, unwrap } from '../../shared/api/client';
import type { components } from '../../shared/api/schema';
import { useReloadOnConflict } from '../../shared/api/useReloadOnConflict';
import { ticketKeys } from '../tickets/api';

type Schemas = components['schemas'];
export type InboundMessageItem = Schemas['InboundMessageItem'];
export type InboundMessageDetail = Schemas['InboundMessageDetail'];
export type InboundMessageStatus = Schemas['InboundMessageStatus'];
export type InboundReviewReason = NonNullable<Schemas['InboundReviewReason']>;

/** The statuses the queue lists; dropped auto replies are never listed. */
export const LISTED_STATUSES = ['review', 'applied', 'attached', 'discarded'] as const satisfies readonly InboundMessageStatus[];
export type ListedStatus = (typeof LISTED_STATUSES)[number];
export const REVIEW_STATUS: ListedStatus = 'review';

export const inboundKeys = {
  all: ['inbound-mail'],
  list: (status: ListedStatus, page: number, pageSize: number) => ['inbound-mail', 'list', status, page, pageSize],
  detail: (id: string) => ['inbound-mail', 'detail', id],
} as const;

export function useInboundMessages(status: ListedStatus, page: number, pageSize: number) {
  return useQuery({
    queryKey: inboundKeys.list(status, page, pageSize),
    queryFn: () => unwrap(api.GET('/api/v1/inbound-mail', { params: { query: { status, page, pageSize } } })),
  });
}

export function useInboundMessage(id: string) {
  return useQuery({
    queryKey: inboundKeys.detail(id),
    queryFn: () => unwrap(api.GET('/api/v1/inbound-mail/{id}', { params: { path: { id } } })),
  });
}

/** Stores the returned detail and refreshes the lists; an attach also writes a ticket note. */
function useStoreMessage(id: string) {
  const queryClient = useQueryClient();
  const reloadOnConflict = useReloadOnConflict(inboundKeys.detail(id));
  return {
    onSuccess: (message: InboundMessageDetail) => {
      queryClient.setQueryData(inboundKeys.detail(message.id), message);
      void queryClient.invalidateQueries({ queryKey: inboundKeys.all });
      void queryClient.invalidateQueries({ queryKey: ticketKeys.all });
    },
    onError: reloadOnConflict,
  };
}

/** "Kayda ekle": adds the message to the ticket as an internal note. */
export function useAttachInboundMessage(id: string, version: number) {
  const store = useStoreMessage(id);
  return useMutation({
    mutationFn: (ticketNumber: string) => unwrap(api.POST('/api/v1/inbound-mail/{id}/attach', { params: { path: { id } }, body: { ticketNumber, version } })),
    ...store,
  });
}

export function useDiscardInboundMessage(id: string, version: number) {
  const store = useStoreMessage(id);
  return useMutation({
    mutationFn: (note: string) => unwrap(api.POST('/api/v1/inbound-mail/{id}/discard', { params: { path: { id } }, body: { note, version } })),
    ...store,
  });
}

/** "Ad <adres>" when the mail named the sender, else the address alone. */
export const senderText = (message: { fromAddress: string; fromName: string | null }) =>
  message.fromName ? `${message.fromName} <${message.fromAddress}>` : message.fromAddress;
