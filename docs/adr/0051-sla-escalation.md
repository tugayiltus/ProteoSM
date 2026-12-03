# ADR-0051: SLA Escalation on Breach

**Date**: 2026-12-03
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

When a ticket's SLA target is breached, only the assignee (or the team) gets the `sla_breached` mail (ADR-0018). Nobody above the team learns about it unless they open the reports. Small teams need one named person to hear about each breach, without a workflow engine, chains or automatic reassignment. Owner decisions 2026-12-03: one global contact with an optional team override, breach only, ticket timers only.

## Decision

- **Contacts.** `system_settings.escalation_user_id` holds the global contact; `teams.escalation_user_id` overrides it for one team. Both are optional and have a restrict foreign key to `users`. A new or changed contact must be an active admin or IT staff (`teams.escalation_contact_invalid`). A kept contact that later becomes inactive does not block other changes to the same form.
- **Trigger.** `MonitorSlaHandler` adds one `sla_escalated` outbox event in the same transaction as the breach claim (conditional update of `breached_at`). Two Workers therefore write one escalation per breached metric. Payload: metric and due time. Problem timers (ADR-0046) do not escalate.
- **Recipient at dispatch.** `EscalationRecipient` resolves the contact from current data: the ticket team's contact, else the global one.
  - No contact: the outbox event is skipped with `skip_reason = no_contact` and no timeline event.
  - Inactive contact: skipped, `contact_inactive`.
  - Contact who cannot work the ticket (`TicketViewer.CanWork`): skipped, `contact_no_access`. No ticket data reaches that user.
  - Otherwise one email from template `sla_escalated` (SLA variable set).
- **Timeline.** The dispatcher writes one internal `sla_escalated` ticket event with `metric`, `recipientName`, `reason` and `outboxEventId`. The timeline API adds `deliveryStatus` (`queued`, `sent`, `failed`, `skipped`) for this kind only, read from the outbox row and its delivery. Employees never see it.
- **No ticket change.** Escalation never changes team, assignee or priority. The `sla_breached` mail stays as it is.
- `notification_outbox.skip_reason` (nullable, max 50) stores why an event reached nobody.

Commits: `4faa1fbb` (contacts, schema, template), `dd266403` (monitor, dispatcher, timeline), `465a9fcd` (admin pickers, timeline UI).

## Alternatives Considered

### Alternative 1: Resolve the recipient in the monitor
- **Pros**: The outbox row names its recipient; no lookup at dispatch.
- **Cons**: A contact changed or deactivated between breach and dispatch would still get the mail. The monitor would need team and user data it does not read today.
- **Why not**: Dispatch-time resolution follows current data and keeps the monitor's transaction small.

### Alternative 2: Escalation chains with levels and reassignment
- **Pros**: Matches larger ITSM tools; can move work automatically.
- **Cons**: Needs a rule editor, level timers and conflict rules with manual assignment; much more to test and explain.
- **Why not**: Out of scope for v1 (owner decision). One extra mail covers the need.

### Alternative 3: Add the contact to the `sla_breached` recipients
- **Pros**: No new event type or template.
- **Cons**: One template for two audiences; no separate delivery state or skip reason; the contact would also get warnings if the set grows.
- **Why not**: A separate event keeps the text, the audit trail and the timeline state clear.

## Consequences

### Positive
- Every breach reaches one named person, or the team sees on the timeline why it did not.
- Two Workers cannot double the mail; the existing breach claim guards it.
- No change to ticket ownership, so escalation cannot fight manual work.

### Negative
- One more template and event type to maintain; translation coverage includes them.
- The test reset must re-seed `system_settings`, because truncating `users` with CASCADE now also empties it.

### Risks
- A contact without team membership gets `contact_no_access` and no mail; admins must pick an admin or a team member. The settings and team forms say which flow the field affects.
- The team list now carries the contact so the edit form can send it back; a client that omits the field clears the contact (the update replaces it).
