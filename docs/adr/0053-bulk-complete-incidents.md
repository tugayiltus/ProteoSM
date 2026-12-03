# ADR-0053: Bulk Completion of Incidents from a Resolved Problem

**Date**: 2026-12-04
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

A problem often has many linked incidents (ADR-0034). When the problem is resolved, each incident is still completed by hand, one by one, with the same resolution text. Completing a ticket has rules (status, team rights, outcome, version check, SLA stop, completion mail) that already live in `CompleteTicketHandler`. Owner decisions 2026-12-04: start only from a `resolved` problem, at most 50 incidents per run, and the requester gets only the normal `ticket_completed` mail (no second `ticket_cause_resolved`).

## Decision

- **Preview.** `GET /api/v1/problems/{number}/bulk-complete` returns the problem's resolution as the proposed text, `maxTickets` (50) and every linked incident with requester, status, version, open task count, `isEligible` and a reason: `already_closed`, `on_hold` or `no_access` (`BulkCompleteReasons`). Read only.
- **Commit.** `POST /api/v1/problems/{number}/bulk-complete` takes one shared resolution and a list of `{ number, version }` (1–50, no duplicates). Each incident goes through `CompleteTicketHandler` with outcome `resolved` and its own save. A changed version gives `changed`, a lost right `no_access`, a domain rule its error code; an incident not linked to the problem gives `not_linked` and is never touched. The result is partial and lists every row; nothing rolls back.
- **Gate.** Both routes need a `resolved` problem (`problems.bulk_not_resolved`, 409) and a viewer in the problem's owner team or an admin (403 for other staff). Employees get 404 (ADR-0034). In the preview, an incident the viewer cannot open shows number, subject and status only (`no_access`, no requester, version or task count), as in the linked list.
- **Audit and mail.** Each completed incident writes its normal timeline event, audit row and `ticket_completed` outbox event. The run adds one `problems.bulk_completed` audit row with the counts.
- **Tracker.** `IAppDbContext.ClearTracked()` is new. The handler clears the tracker after each row, so a save that failed after a change (a race between load and save) is not sent again with the next row. A stale version given by the client fails before any change (`SetExpectedVersion`), so the tests do not reach this case.
- **UI.** The İlgili arızalar panel of a resolved problem shows "Bağlı arızaları tamamla" to the owner team and admins while an incident is open. The dialog warns that the text is public, lets the agent untick rows, then shows completed and skipped counts with reasons.

Commit: `3a4b76c9`.

## Alternatives Considered

### Alternative 1: One transaction for the whole run
- **Pros**: All or nothing; simple result.
- **Cons**: One changed incident blocks all others; long lock on up to 50 tickets.
- **Why not**: Partial success with a per-row report fits the owner's "complete what you can" use.

### Alternative 2: A new DI scope per incident (`IServiceScopeFactory`)
- **Pros**: Full isolation of the DbContext per row.
- **Cons**: More code; the actor and request context must be carried into each scope.
- **Why not**: Clearing the tracker of the one context gives the same isolation for this flow.

### Alternative 3: Complete automatically when the problem is resolved
- **Pros**: No extra step.
- **Cons**: No chance to check the public text or skip incidents that are not really fixed.
- **Why not**: The agent confirms the text and the list in a preview first.

## Consequences

### Positive
- Many incidents close in one step with the same rules, events and mails as a single completion.
- A partial failure never hides: every skipped row has a reason.

### Negative
- Up to 50 sequential saves in one request.
- The shared text is the same for every requester.

### Risks
- The preview can go stale; the version check skips changed incidents instead of overwriting them.
