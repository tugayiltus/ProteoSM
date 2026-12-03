# Plan: Known error suggestion (backlog item 3)

Spec: `docs/superpowers/specs/2026-11-28-backlog-known-error-suggestion.md` (owner decisions 2026-12-04). ADR-0052.

| # | Step | Check | Status |
|---|------|-------|--------|
| 1 | `GetTicketKnownErrorsHandler` + `GET /tickets/{number}/known-errors` (service match, `known_error`, max 5, total, article flag; employee 404) | `TicketKnownErrorTests` 5/5; red with status filter, staff check and limit removed (3 fail) | done |
| 2 | `ProblemDetail.articleIsPublic` | `Published_employee_article_is_marked_public_on_the_card_and_the_problem` | done |
| 3 | `tools/gen-api-types.sh` | exit 0, `schema.d.ts` has `TicketKnownErrors` | done |
| 4 | Card `TicketKnownErrorsCard` (link, insert article link only, linked token, show all, no-service hint) + `CommentBoxHandle.insertReply` | `TicketKnownErrorsCard.test.tsx` 7/7; red with article guard and loading guard removed (2 fail) | done |
| 5 | Publish hint in `ProblemArticleBox` | `ProblemDetailPage.test.tsx` 18/18 | done |
| 6 | Index check | `ix_problems_service_id` covers the filter; no migration | done |
| 7 | Gates | `tools/lint.sh` exit 0; tickets + problems frontend 140/140; problem integration tests 57/57 | done |
| 8 | Phase end | full `tools/test.sh`, `tools/e2e.sh`, `tools/ui-qa.sh` | pending (phase end) |
