/**
 * @input SLA policy targets.
 * @output Service target rows for the policy form, one per service, kind and priority (ADR-0050).
 * @position Shared by the SLA policy page and its service targets section.
 */
import type { PolicyTargetItem, Priority, TicketKind } from './api';

/** One row of the section: both metrics of one service, kind and priority. */
export interface ServiceTargetDraft {
  key: string;
  serviceId: string | null;
  kind: TicketKind;
  priority: Priority;
  firstResponse: number | null;
  resolution: number | null;
  alwaysOpen: boolean;
}

/** Groups the policy's service targets into one row per service, kind and priority. */
export function toServiceDrafts(targets: readonly PolicyTargetItem[]): ServiceTargetDraft[] {
  const rows = new Map<string, ServiceTargetDraft>();
  for (const target of targets) {
    if (target.serviceId == null) {
      continue;
    }
    const key = `${target.serviceId}-${target.kind}-${target.priority}`;
    const row = rows.get(key) ?? {
      key,
      serviceId: target.serviceId,
      kind: target.kind,
      priority: target.priority,
      firstResponse: null,
      resolution: null,
      alwaysOpen: target.alwaysOpen ?? false,
    };
    rows.set(key, target.metric === 'first_response' ? { ...row, firstResponse: target.targetMinutes } : { ...row, resolution: target.targetMinutes });
  }
  return [...rows.values()];
}

/** A new empty row; the key only has to be unique inside the draft. */
export function newServiceDraft(index: number): ServiceTargetDraft {
  return { key: `new-${index}`, serviceId: null, kind: 'incident', priority: 'p2', firstResponse: null, resolution: null, alwaysOpen: true };
}
