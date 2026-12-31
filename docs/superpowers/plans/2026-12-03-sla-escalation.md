# Plan: SLA escalation (backlog item 2)

Spec: `docs/superpowers/specs/2026-11-28-backlog-sla-escalation.md` (owner decisions 2026-12-03). Builds on ADR-0018 (SLA monitor), ADR-0014/0015 (outbox, leases), ADR-0016 (templates), ADR-0013 (ticket scope), ADR-0042 (system settings).

## Scope rulings (small open points decided from the spec)

- Contact (owner): one global contact `system_settings.escalation_user_id`; a team can set `teams.escalation_user_id`, which overrides the global one. Both optional.
- Trigger (owner): breach only, ticket timers only. Problem timers (ADR-0046) keep their current mails; no escalation in v1.
- The monitor adds one `sla_escalated` outbox event in the same transaction as the breach claim, so the conditional update keeps it to one per instance even with two Workers. Payload: metric, due time.
- The recipient is resolved at dispatch from current data: the ticket's team override, else the global contact.
  - No contact configured: the outbox event is skipped; no timeline event (nothing was promised).
  - Contact inactive: skipped, reason `contact_inactive`.
  - Contact cannot work the ticket (`TicketViewer.CanWork`: admin, or IT staff in the ticket's team): skipped, reason `contact_no_access`. No ticket data reaches that user.
- The outbox row stores the skip reason (`outbox_events.skip_reason`, nullable).
- Timeline: the dispatcher writes one internal ticket event `sla_escalated` with `metric`, `recipientName` (when there is one), `reason` (when skipped) and `outboxEventId`. The timeline API adds `deliveryStatus` for this kind only: `queued` (delivery pending or sending), `sent`, `failed`, `skipped`. Employees never see it (internal).
- The assignee breach mail (`sla_breached`) stays unchanged; the escalation mail is extra.
- v1 never changes team, assignee or priority. No chains, no warning-level escalation.
- Template `sla_escalated` (Turkish default text) with the SLA variable set; no internal notes.
- Contact pickers list active admins and IT staff. Deactivating a user does not clear the setting; the dispatcher skips with `contact_inactive`, and the settings page shows the user as inactive.
- `/admin/email-deliveries` already lists deliveries by event type; `sla_escalated` gets its Turkish label there (no new filter work unless the list lacks a type filter).

## Tasks

### Task 1: Settings, team field, migration (done 2026-12-03)
- `SystemSettings.EscalationUserId`, `Team.EscalationUserId` (FK restrict to users), `OutboxEvent.SkipReason`, ticket event kind `sla_escalated` (check constraint), event type `sla_escalated` + template seed row. Migration `SlaEscalation`.
- Settings API: get/update carry `escalationUserId`; validator: active admin or IT staff. Team API: create/update carry `escalationUserId`, same rule. Error code + Turkish text. Audit values include the field.
- Tests: integration tests for both endpoints (valid, inactive user, employee rejected).
- Check: focused tests green; `tools/gen-api-types.sh`; `TranslationCoverageTests` green.

### Task 2: Monitor and dispatcher (done 2026-12-03)
- `MonitorSlaHandler`: breach adds `sla_escalated` outbox event.
- `RecipientResolver` / dispatcher: escalation resolution and skip reasons; dispatcher writes the internal `sla_escalated` ticket event.
- Timeline read: `deliveryStatus` for `sla_escalated`.
- Tests: integration tests for spec scenarios 1–7 (two concurrent monitor runs → one outbox row; second metric → second mail; inactive → skipped + breach mail still goes; no access → skipped; SMTP failure → failed; team/assignee/priority unchanged; paused → none). Red-proof one guard.
- Check: focused tests green; `tools/lint.sh` exit 0.

### Task 3: Admin UI and timeline (done 2026-12-03)
- System settings page: "SLA eskalasyon alıcısı" picker. Team form: override picker with the hint "Boşsa genel alıcı kullanılır".
- Timeline: "Eskalasyon bildirimi: <ad>" with a status token (Kuyrukta, Gönderildi, Hata, Atlandı + reason).
- i18n: event label, statuses, reasons, template/event-type label.
- Tests: page tests, timeline test.
- Check: vitest focused green; `tools/lint.sh` exit 0.

### Task 4: ADR and gates (done 2026-12-03)
- `docs/adr/0051-sla-escalation.md`; amendment to ADR-0018; index row.
- Phase end: `tools/test.sh`, stop dev services, `tools/e2e.sh`, `tools/ui-qa.sh`, `tools/dev-service.sh start`.
- Docs that will need a line (not edited without a request): `capabilities.md`, user guide admin pages (teams, settings).
