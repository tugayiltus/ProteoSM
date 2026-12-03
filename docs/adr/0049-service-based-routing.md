# ADR-0049: Service-Based Routing

**Date**: 2026-12-03
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Every new ticket goes to the one active default intake team (`teams.is_default_intake`). A "VPN" request reaches the network team only after the service desk transfers it by hand. Services (ADR-0036) have an owner team, but ADR-0036 states that the service never routes a ticket. Since ADR-0048, requests opened through a service option carry the option's service, so the server knows the service at creation.

## Decision

- At creation, `TicketFactory` takes an optional requested service. The domain rule `TicketRouting.Decide` (`ProteoSM.Domain/Tickets/TicketRouting.cs`) picks the service's owner team when the service exists and is active, the team is active, and the team has at least one active member. Otherwise the default intake team takes the ticket, with the first failing reason: `service_missing`, `service_inactive`, `team_inactive`, `team_empty`. Commits `fb0bae74` (rule), `ba66b01d` (factory, migration `TicketEventRouted`).
- The owner team without an active member sends the ticket to the default team (Tugay's decision).
- In this version only requests created through a service option with a service are routed (ADR-0048 covers requests only). Incidents, QR incidents (ADR-0028) and related requests keep the default intake team. Monitoring alerts (ADR-0041) keep their source team; they do not use `TicketFactory`.
- The server decides the team. The create payloads have no team field; a client-sent `teamId` is ignored.
- A ticket with a requested service gets an internal timeline event `routed` with `routedBy` (`service` or `default`), `reason` and `teamId`. It is internal, because employees must not see owner teams or the reason (ADR-0036, ADR-0048). The ticket keeps the service when it is active (ADR-0048 rule).
- A later service change (set-service, ADR-0036) never moves the team; a transfer stays its own action.
- No team hint on the employee form, no "routing correction" report count and no per-category fallback in this version.

## Alternatives Considered

### Alternative 1: Always route to the owner team
- **Pros**: Simple; the service decides alone.
- **Cons**: A ticket can land in an inactive or empty team and wait unseen.
- **Why not**: Tugay chose the default team when the owner team cannot work on the ticket.

### Alternative 2: Let the employee pick a team
- **Pros**: No catalogue setup.
- **Cons**: Employees do not know the IT teams; exposes internal structure.
- **Why not**: Against ADR-0036 and ADR-0048; the server decides.

### Alternative 3: Record routing on the public `created` event
- **Pros**: No new event kind and no migration.
- **Cons**: Employees read public event data; team ids and reasons would reach them.
- **Why not**: Internal data stays internal.

## Consequences

### Positive
- Requests reach the right team without a manual transfer by the service desk.
- IT sees in the timeline why a ticket went to the default team and can fix the catalogue.

### Negative
- Incidents are not routed until service options cover incidents.
- A new event kind needs a migration of the `ck_ticket_events_kind` check constraint.

### Risks
- N-1 images on the N schema cannot read `routed` events. A rollback restores the pre-update archive (rollback drill), so the old version never sees them.
- An admin who changes a service's owner team changes the target of new requests at once; the change is audited on the service.
