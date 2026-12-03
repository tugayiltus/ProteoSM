# Plan: Critical outage (backlog item 5)

Spec: `docs/superpowers/specs/2026-11-28-backlog-critical-outage.md` (owner decisions 2026-12-04: manual announcement step, no email, grouping only). ADR-0054.

## Rulings (small open points decided during design)

- An outage has no counter number; it is addressed by its id (`/outages/{id}`). Its title is the service name.
- Any active IT staff member or admin declares. The declarer is the first coordinator. Writes after that (edit, update entry, link, unlink, end): coordinator, admin, members of the service's owner team. A link or unlink is also allowed to whoever may work the incident (same rule as problem links, ADR-0034).
- Update entries are internal only in v1. The employee line is one field (`publicText`) on the outage. Employees reach nothing: every outage route answers 404.
- The announcement is a manual second step for admins (ADR-0042 keeps announcements admin-only): "Duyuru hazırla" opens the admin announcement form prefilled with the service name and the public text. Ending the outage does not end the announcement; the end dialog reminds the admin.
- Declaring from an incident: the UI offers it on P1 incidents; the API accepts any incident the viewer may work. The service comes from the request body (the UI prefills the incident's service).
- A coordinator must be an active IT staff member or admin (`outages.coordinator_not_staff`). A deactivated coordinator stays on the outage until someone reassigns.
- An ended outage takes no edit, entry, link or unlink (`outages.ended`, 409).
- One active outage per service: unique partial index plus a check under `SerializationLocks.OutageLink`; one outage per incident: unique index on `outage_tickets.ticket_id`.
- Red-proof of step 3: the write rule and the employee 404 were removed and two tests failed. The 409 check has a second guard (the unique index, translated to the same code), so removing only the check keeps the test green by design.
- Red-proof of step 6: each of the scope link (`canOpen`), the staff-only ticket card, the P1 offer and the announcement prefill reading failed its test when removed. The write actions have two guards (the action card hides, and each button checks); removing both failed the test, removing one did not.
- The ticket outage card renders nothing while it loads, so an unlinked incident never flashes an empty card.

| # | Step | Check | Status |
|---|------|-------|--------|
| 1 | Domain `Outage`, `OutageUpdate`, `OutageTicketLink`, ticket event kinds `OutageLinked`/`OutageUnlinked` | `OutageTests` (domain) green; red with the ended guard removed | done |
| 2 | EF config + migration `Outages` (unique partial index per service, unique ticket link) | `tools/add-migration.sh Outages`; integration tests run on it | done |
| 3 | Handlers + endpoints: declare, list, get, edit, add entry, link, unlink, end, `GET /tickets/{number}/outage` | `OutageTests` (integration) cover acceptance 1–7; red-proof on the 409 check, the scope check and the employee 404 | done |
| 4 | Error codes, audit actions, Turkish texts | `TranslationCoverageTests` green | done |
| 5 | `tools/gen-api-types.sh` | exit 0 | done |
| 6 | Frontend: `features/outages` (api, card, detail page, declare/edit/end dialogs), service detail card, ticket card, İş listem section, admin announcement prefill | vitest for outages + services + tickets + workspace + admin announcements; red-proof | done |
| 7 | Gates | `tools/lint.sh` exit 0; focused tests | done |
| 8 | Phase end | full `tools/test.sh`, `tools/e2e.sh`, `tools/ui-qa.sh` | pending (phase end) |
