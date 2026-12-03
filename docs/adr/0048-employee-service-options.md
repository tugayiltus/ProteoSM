# ADR-0048: Employee Service Options

**Date**: 2026-12-03
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Employees open requests by picking a request type. Request type names are written for IT staff, and the service catalogue (ADR-0036) is visible only to IT staff. An employee who does not know the right type picks a wrong one or the first one, and the ticket reaches IT without a service. Later work (service routing, service SLA) needs `Ticket.ServiceId` on requests that employees open.

## Decision

- A new catalogue entity `ServiceOption` (table `service_options`): title (unique, Turkish case ignored), optional short summary, one request type, optional service, sort order, active flag. Admins manage it at `/admin/service-options` (`GET`/`POST /api/v1/admin/service-options`, `PUT /{id}`, `POST /{id}/deactivate|reactivate`), audited like other catalogue entries. Commits `04cbbc01` (admin API, migration `ServiceOptions`) and `4611ae56` (domain).
- Requests only in this version. Incidents keep their current form.
- Employees read `GET /api/v1/reference/service-options`: active options whose request type is active, with id, title, summary, request type id and name, and the approval flag. No service, team or SLA data reaches employees. Commit `5ea756fc`.
- The new request page shows "Ne lazım?" above the request type when at least one option exists. Choosing an option fills the request type; changing the type by hand clears the option. `POST /api/v1/tickets/requests` takes an optional `serviceOptionId`. The server checks that the option is active (else 409 `common.reference_inactive`) and belongs to the sent type (else 409 `tickets.service_option_type_mismatch`), then sets `Ticket.ServiceId` from the option's service when that service is active. The ticket stays in the single ticket table (ADR-0009); the option itself is not stored on the ticket.
- Code and API in English, Turkish texts only in the locale files (ADR-0006).

## Alternatives Considered

### Alternative 1: Generate options from request types
- **Pros**: No new entity or admin screen; nothing to keep in sync.
- **Cons**: Type names stay IT wording; one type cannot appear under several employee-friendly titles; no place for a summary or a service.
- **Why not**: Tugay chose admin-written options mapped to a request type.

### Alternative 2: Show the service catalogue to employees
- **Pros**: One list for IT and employees; the service is chosen directly.
- **Cons**: Exposes internal service names, owner teams and assets; services do not map one-to-one to request types.
- **Why not**: The catalogue stays internal (ADR-0036); employees see only titles and summaries.

## Consequences

### Positive
- Employees choose from plain titles; the right request type and service follow.
- Requests opened through an option carry `ServiceId`, which service routing and service SLA can use.
- The picker hides itself when no option exists, so installs without options keep the old form.

### Negative
- One more catalogue list for admins to maintain.
- A deactivated request type hides its options from employees until it is active again; the admin list marks those options with "Talep tipi pasif".

### Risks
- An option whose service is later deactivated still creates requests, but without a service. The admin sees the service name in the list and can edit the option.
- Request types renamed or merged later can leave options with misleading titles; admins must review the list after such changes.

## Amendment 2026-12-03

An inactive or missing service option returns 409 `tickets.service_option_inactive`, not `common.reference_inactive`, so the request form can reload the options (commit `c1dfc74d`). An admin can edit an option that keeps its current inactive request type or service; a newly chosen type or service must be active. Since ADR-0049, the option's service also routes the request.
