# ADR-0050: Service-Specific SLA Targets

**Date**: 2026-12-03
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

SLA targets (ADR-0018) depend on kind, priority and, for requests, an optional request-type override. Every target counts business time on the one company calendar. Some services need a different promise: an ERP outage must get a fast first response, and a production line runs at night and on weekends. Services (ADR-0036) were explicitly kept free of SLA. Since ADR-0048 and ADR-0049, a request opened through a service option carries its service at creation.

## Decision

- An `sla_targets` row can name a service (`service_id`). A service row keeps the kind, priority and metric of the cell it overrides. It never also names a request type (`ck_sla_targets_service_or_type`). Commits `fa3490a0` (domain), `1ee66d3e` (persistence, API, tracker, admin page; migration `ServiceSlaTargets`).
- Precedence: request-type target, then service target, then the default target (`SlaPolicySnapshot.TargetFor`). A cell with no service row falls back to the default.
- A service row can use a 7/24 calendar (`always_open`): its timer counts wall-clock time and skips the company hours and holidays (`BusinessCalendarRules.Always`). Only service rows can be 7/24 (`ck_sla_targets_always_open`).
- Service rows are part of the immutable policy version. Saving them makes a new version, and running timers keep the version they started on (ADR-0018). Policy completeness counts only default rows.
- The admin form takes the warning percent of a service row from the default target of the same cell. The API checks only that the service exists; a saved row of an inactive service is kept.
- `sla_instances` stores the rule that chose the target (`target_rule`: `default`, `request_type`, `service`) and `always_open`. The migration sets `request_type` on running timers whose version holds a matching request-type override.
- The ticket's service at creation picks the target. A priority change re-targets with the current service, and the elapsed time is counted under the old calendar mode before the new mode applies. A later service change (set-service, ADR-0036) never re-targets a timer.
- A company calendar change does not re-plan a 7/24 timer.
- The SLA badge shows the rule (when it is not the default) and "7/24"; it does not show the service name. Incidents get a service only after creation, so in this version service targets reach requests created through a service option (ADR-0048).

## Alternatives Considered

### Alternative 1: Service hours on the service (own calendar per service)
- **Pros**: Any opening hours per service, not only 7/24.
- **Cons**: A calendar editor per service, holiday sets per service and re-plans on each calendar change; much larger change.
- **Why not**: The real need is "company hours" or "always"; one flag covers it.

### Alternative 2: Re-target when the service changes
- **Pros**: The timer always follows the current service.
- **Cons**: Setting a service on a closed or late ticket would rewrite its SLA result; ADR-0036 keeps set-service free of SLA effects.
- **Why not**: The service at creation decides, like the routing in ADR-0049.

### Alternative 3: Service target wins over the request-type target
- **Pros**: One service promise for every request of that service.
- **Cons**: A request type is the narrower definition; the admin set it on purpose.
- **Why not**: The most specific rule wins.

## Consequences

### Positive
- Critical services get their own targets without new priorities or request types.
- Night and weekend services get a timer that matches their real hours.
- The timer records which rule chose its target, so a report or the badge can explain it.

### Negative
- Incidents use service targets only once incidents are opened with a service.
- The admin form has one more table to keep consistent with the default targets.

### Risks
- N-1 images on the N schema ignore service rows and `always_open`; a rollback restores the pre-update archive (rollback drill).
- A wrong 7/24 flag makes timers breach at night; the badge shows "7/24" so staff can see it.
