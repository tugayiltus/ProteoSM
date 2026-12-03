# ADR-0052: Known Error Suggestion on the Incident

**Date**: 2026-12-04
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Problems reach `known_error` with a root cause and a workaround (ADR-0034), and services tag both tickets and problems (ADR-0036). An agent reading a new incident does not see that its service already has a known error; the incident shows a problem only after someone links it by hand. The workaround and root cause are internal: only a published, employee-visible article may reach the requester (ADR-0019). Owner decisions 2026-12-04: match by service only, a publish hint (not a block) on the problem, and no automatic block of free text in public replies.

## Decision

- **Endpoint.** `GET /api/v1/tickets/{number}/known-errors` returns `{ total, items }`: problems with the incident's `service_id` and status `known_error`, newest `known_error_at` first, at most 5 (`GetTicketKnownErrorsHandler.Limit`). The ticket loads through `TicketScope`; a viewer without internal access (employee) gets 404, as for `GET /tickets/{number}/problem`. A request or an incident without a service gets an empty result.
- **Item.** Number, title, impact, workaround, `articleId`, `articleTitle` and `articleIsPublic` (article `published` and visibility `employees`).
- **Match.** Service only. No category or text match.
- **Card.** The incident detail shows "Bilinen hatalar" to IT staff and admins. Per row: "Probleme bağla" (existing link rules) while the incident has no problem, else a "Bağlı" token on the linked one; "Yanıta ekle" adds `Title: /kb/{id}` to the public reply draft only when `articleIsPublic`, else it is disabled with "Yayımlanmış çalışan makalesi yok". The workaround text is never copied. `knowledge.internal_article_in_public_reply` on the server stays the final check. "Tümünü göster (n)" opens `/problems?serviceId=…&status=known_error` when there are more rows than shown.
- **Publish hint.** `ProblemDetail.articleIsPublic` is new. The "Bilinen hata makalesi" box shows a hint while a known error has no published employee article. It blocks nothing.
- **No new index.** The query filters by `ix_problems_service_id`; the known errors of one service are few, so `problems(service_id, status)` is not needed.
- **Free text.** An agent who types the workaround into a public reply is not blocked.

Commit: `f401969d`.

## Alternatives Considered

### Alternative 1: Use `GET /problems?serviceId=…&status=known_error` from the card
- **Pros**: No new endpoint.
- **Cons**: The list item has no article state, and the call needs the service id on the client; scope follows the problem list, not the ticket.
- **Why not**: A ticket-scoped endpoint keeps the employee 404 rule of ADR-0034 and returns the article flag the reply needs.

### Alternative 2: Also match by category or text
- **Pros**: Helps incidents without a service.
- **Cons**: Noisy matches; text matching needs ranking rules.
- **Why not**: Owner decision: service only in v1. The card asks for a service instead.

### Alternative 3: Copy the workaround into the reply
- **Pros**: One click, no article needed.
- **Cons**: The workaround is internal text; copying it leaks internal notes to the requester.
- **Why not**: Only published employee articles reach requesters (ADR-0019).

## Consequences

### Positive
- Agents see known errors of the service while reading the incident and link it in one click.
- Requesters get a stable article link, never internal text.

### Negative
- Incidents without a service get no suggestions.
- One more request on the incident detail for IT staff.

### Risks
- A known error without a published article gives no reply help; the publish hint on the problem is the only nudge.
