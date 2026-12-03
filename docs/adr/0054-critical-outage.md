# ADR-0054: Critical Outage per Service

**Date**: 2026-12-04
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

When one service goes down, many incidents arrive for the same cause. IT staff need one place that says "this service is down", who coordinates, what employees are told, and which incidents belong to it. The backlog spec (`docs/superpowers/specs/2026-11-28-backlog-critical-outage.md`) asked for this. Owner decisions on 2026-12-04: the announcement is a manual step, no email goes out, and the outage only groups incidents (it does not complete them).

Commits: `18165572` (domain, migration `Outages`, handlers, endpoints), `b0faf92d` (frontend).

## Decision

- New aggregate `Outage` (table `outages`) with `OutageUpdate` entries and `OutageTicketLink` rows. An outage has no counter number; it is addressed by id at `/outages/{id}` and titled by its service.
- At most one active outage per service (unique partial index plus a check under `SerializationLocks.OutageLink`). One outage per incident (unique index on `outage_tickets.ticket_id`).
- Any active IT staff member or admin declares; the declarer is the first coordinator. Edit, update entry, link, unlink and end: coordinator, admin, or a member of the service's owner team. A link or unlink is also allowed to whoever may work the incident (same rule as problem links, ADR-0034). An ended outage takes no further writes (`outages.ended`, 409).
- Employees reach nothing: every outage route answers 404. Update entries are internal; the employee line is one field, `publicText`.
- The announcement stays admin-only (ADR-0042). "Duyuru hazırla" opens the admin announcement form prefilled through the `title` and `body` query parameters, level `warning`. Ending the outage does not end the announcement; the end dialog reminds the admin.
- UI: an outage card on the service detail page and on the incident detail page (IT staff and admins), a "Süren kesintiler" section on İş listem, and the outage detail page. The incident card offers a declaration on P1 incidents with a service; the API accepts any incident the viewer may work.

## Alternatives Considered

### Alternative 1: Use a problem record for the outage
- **Pros**: No new table; linking incidents and the problem page already exist.
- **Cons**: A problem tracks a root cause over days; an outage is a live, short event with a coordinator and an employee-facing text. Mixing both blurs the problem list and its rules (ADR-0034).
- **Why not**: Different life cycle and audience.

### Alternative 2: Create the announcement automatically on declare
- **Pros**: One step; employees see the banner at once.
- **Cons**: IT staff would publish to every employee, against ADR-0042; a wrong declaration reaches everyone.
- **Why not**: Owner chose the manual admin step.

### Alternative 3: End linked incidents when the outage ends
- **Pros**: Less manual work.
- **Cons**: An incident may have a second cause; a public resolution would go out without review.
- **Why not**: Owner chose grouping only; bulk completion stays on problems (ADR-0053).

## Consequences

### Positive
- One page per outage with coordinator, public text, timeline and incidents.
- Service and incident pages show the outage where staff already work.

### Negative
- An admin must still publish and end the announcement by hand.
- Update entries are internal only; employees see only the announcement.

### Risks
- An announcement left live after the outage ends misleads employees. The end dialog reminder is the only guard.
