# Plan: Service-specific SLA (backlog item 4)

Spec: `docs/superpowers/specs/2026-11-28-backlog-service-sla.md` (owner decisions 2026-12-03). Builds on ADR-0018 (policy versions), ADR-0036 (service catalogue), ADR-0049 (service routing sets the service at creation).

## Scope rulings (small open points decided from the spec)

- Precedence (owner): request-type target > service target > default target, per kind, priority and metric. A metric missing from a service's rows falls back to the default.
- A service target keeps the ticket kind (row per service × kind × priority × metric), like the default matrix; the admin row is service + kind + priority with both metrics and one 7/24 switch.
- 7/24 (`always_open`) is allowed only on service targets; default and request-type targets use the company calendar. No per-service hours or holidays (owner).
- Warning percent of a service row: the admin form copies the default target's warning percent of the same kind, priority and metric; the API takes any valid value.
- Service reference check: existence only, like request types (an inactive service's row may be kept in the next version; new tickets cannot get an inactive service, ADR-0049).
- The instance stores the rule it uses (`target_rule`: `default`, `request_type`, `service`) and `always_open`; a priority change re-targets both from the instance's own version. A service change never re-targets (owner). A company calendar change does not re-plan 7/24 instances.
- Badge: the rule as text ("Hizmet SLA", "Talep türü SLA") and "7/24"; no service name (the ticket shows its service).
- Incidents get a service only after creation (set-service, ADR-0036): their service target applies on the next priority change (documented limit, spec dependency note).

## Tasks

### Task 1: Domain (done 2026-12-03)
- `BusinessCalendarRules.AlwaysOpen` flag + `BusinessCalendarRules.Always`; `BusinessTimeCalculator` counts wall-clock time for it.
- `SlaTarget`: `ServiceId`, `AlwaysOpen` (only with a service, never with a request type); `SlaPolicySnapshot.TargetFor(kind, priority, requestTypeId, serviceId, metric)` with the precedence above; `SlaTargetRule` enum.
- `SlaInstance`: `TargetRule`, `AlwaysOpen`; every calculation uses the 7/24 rules when set; `ChangeTarget(target, now, rules)` accumulates under the old mode and runs on the new one; `ApplyCalendarChange` skips 7/24.
- Tests: Domain tests for calculator, precedence, instance mode switch, calendar change skip. Red first.
- Check: `dotnet test --solution backend/ProteoSM.slnx --filter-class` on the touched Domain test classes green.

### Task 2: Persistence, policy API, tracker (done 2026-12-03)
- Columns `sla_targets.service_id` (FK restrict), `sla_targets.always_open`, unique key with `service_id`; `sla_instances.target_rule` (check), `sla_instances.always_open`. Migration `ServiceSlaTargets`.
- `PolicyTargetItem` gets `ServiceId`, `AlwaysOpen`; validator rules; service existence check; `PolicyDetail` order.
- `SlaTracker` passes `ticket.ServiceId`; priority change re-targets when minutes, warning, rule or mode differ.
- `TicketSla` gets `Rule`, `AlwaysOpen`.
- Tests: `backend/tests/ProteoSM.Api.IntegrationTests/Sla/ServiceSlaTests.cs` — spec scenarios 1–6 plus validation (always-open without service, service + request type, unknown service).
- Check: focused tests + existing SLA policy tests green; `tools/gen-api-types.sh`; `tools/lint.sh` exit 0.

### Task 3: Admin page and badge (done 2026-12-03)
- `SlaPolicyPage`: "Hizmete özel hedefler" section (add, edit, remove rows; service select, kind, priority, first response, resolution, 7/24), precedence text; service rows kept on save.
- `SlaBadge`: rule and 7/24 text.
- Tests: page and badge tests.
- Check: vitest focused green; `tools/lint.sh` exit 0.

### Task 4: ADR and gates (done 2026-12-03)
- `docs/adr/0050-service-specific-sla.md`; amendment notes on ADR-0018 and ADR-0036 ("a service never changes an SLA"); index row.
- Phase end: `tools/test.sh`, stop dev services, `tools/e2e.sh`, `tools/ui-qa.sh`, restart dev services. Each exit 0.
- Name docs needing a line: `capabilities.md`, user guide SLA admin page.
