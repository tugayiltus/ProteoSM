# Plan: Bulk complete linked incidents (backlog item 6)

Spec: `docs/superpowers/specs/2026-11-28-backlog-bulk-complete.md` (owner decisions 2026-12-04: only from `resolved`, max 50, only `ticket_completed` mail). ADR-0053.

| # | Step | Check | Status |
|---|------|-------|--------|
| 1 | `PreviewBulkCompleteHandler` + `GET /problems/{number}/bulk-complete` (reasons, versions, open tasks; resolved only; employee 404) | `BulkCompleteTests` preview + refusal + 404 | done |
| 2 | `BulkCompleteIncidentsHandler` + `POST` (per-row `CompleteTicketHandler`, partial result, `not_linked`, max 50, one audit row) | `BulkCompleteTests` 8/8; red with link check and resolved gate removed (2 fail) | done |
| 3 | `IAppDbContext.ClearTracked()` after each row | Ruling: guards a save-time race only; a stale client version fails before any change, so no deterministic test reaches it | done |
| 4 | Error code `problems.bulk_not_resolved`, audit `problems.bulk_completed` + Turkish texts | `TranslationCoverageTests` 4/4 | done |
| 5 | `tools/gen-api-types.sh` | exit 0 | done |
| 6 | `ProblemBulkComplete` (button on İlgili arızalar, preview dialog with public warning and untick, result dialog) | `ProblemBulkComplete.test.tsx` 5/5; red with untick filter, empty-text guard and resolved gate removed (3 fail) | done |
| 7 | Gates | `tools/lint.sh` exit 0; problems + tickets frontend 145/145; problem + ticket status integration tests 70/70 | done |
| 8 | Security review fix: owner team or admin only (403), hide requester/version/tasks of incidents the viewer cannot open | `BulkCompleteTests` 9/9; red with the gate and the hiding removed (2 fail) | done |
| 9 | Phase end | full `tools/test.sh`, `tools/e2e.sh`, `tools/ui-qa.sh` | pending (phase end) |
