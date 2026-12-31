# Plan: Service-based routing (backlog item 1)

Spec: `docs/superpowers/specs/2026-11-28-backlog-service-routing.md` (owner decisions 2026-12-03). Builds on ADR-0048 (service options).

## Scope rulings (recorded, small open points decided from the spec and ADR-0048)

- Employees reach a service only through a request service option (ADR-0048: requests only in v1). So routing applies to requests whose option carries a service. Incidents, related requests and QR incidents send no service and keep the default intake team. Monitoring (ADR-0041) does not use `TicketFactory` and is unchanged.
- Routing is recorded as a new internal timeline event `routed` (data `routedBy: service|default`, `reason`, `teamId`), not on the public `created` event: employees must not see team or routing data (ADR-0036, ADR-0048). The event is written only when a service was requested; without a service nothing changes.
- No team hint on the employee form ("Ağ Ekibi kuyruğuna gönderilecek"): it would show the owner team to employees, against ADR-0048. IT sees the routing in the timeline.
- No "Aktar?" hint on set-service in v1 (spec says "may"); set-service never moves the team (existing rule, test added).
- An inactive option service is not stored on the ticket (ADR-0048 rule kept); the routing reason is `service_inactive`.
- A payload `teamId` is ignored by binding; the server decides (test).

## Tasks

### Task 1: Domain routing rule (done 2026-12-03)
- Create `backend/src/ProteoSM.Domain/Tickets/TicketRouting.cs`: `ServiceRoutingFacts(bool ServiceFound, bool ServiceActive, Guid OwnerTeamId, bool TeamActive, bool TeamHasActiveMember)`, `RoutingFallbackReason { ServiceMissing, ServiceInactive, TeamInactive, TeamEmpty }`, `RoutingDecision(Guid? TeamId, RoutingFallbackReason? Reason)`, `TicketRouting.Decide(facts)`.
- Add `TicketEventKind.Routed`.
- Tests: `backend/tests/ProteoSM.Domain.Tests/Tickets/TicketRoutingTests.cs` (each reason, happy path).
- Check: `dotnet test --solution backend/ProteoSM.slnx --filter-class *TicketRoutingTests` green; red first.

### Task 2: Factory routes by service (done 2026-12-03)
- `TicketFactory.CreateAsync` gets `Guid? serviceId`; loads facts (active members = memberships of active users), falls back to the default intake team, records internal `Routed` event, sets the ticket service when active.
- `CreateRequestHandler` passes the option's service id (no active filter); other callers pass null.
- Migration `TicketEventRouted` (check constraint). `TranslationCoverageTests` if it covers event kinds.
- Tests: `backend/tests/ProteoSM.Api.IntegrationTests/Tickets/ServiceRoutingTests.cs` — scenarios 1–5 and 8 of the spec, plus "no service → no routed event".
- Check: focused tests + `ServiceOptionRequestTests`, `TicketCreationTests` green; `tools/gen-api-types.sh`; `tools/lint.sh` exit 0.

### Task 3: Timeline text (done 2026-12-03)
- `Timeline.tsx` reads `routed` data: "Hizmetin ekibine yönlendirildi" or "Varsayılan ekibe gönderildi" + reason text (`tickets.json`).
- Test in `frontend/src/features/tickets/Timeline.test.tsx` (or the detail page test).
- Check: vitest focused green; `tools/lint.sh` exit 0.

### Task 4: ADR and gates (done 2026-12-03)
- `docs/adr/0049-service-based-routing.md`; amendment notes on ADR-0036 (the "never routes" clause) and ADR-0048 (inactive option code `tickets.service_option_inactive`, commit `c1dfc74d`); index row.
- Phase end: `tools/test.sh`, stop dev services, `tools/e2e.sh`, `tools/ui-qa.sh`, restart dev services. Each exit 0.
- Name docs needing a line: `capabilities.md`, user guide ticket detail.
