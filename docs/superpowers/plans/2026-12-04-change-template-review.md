# Plan: Change template and closing review (backlog item 7)

Spec: `docs/superpowers/specs/2026-11-28-backlog-change-template-review.md` (owner decisions 2026-12-04: single admin approval stays, no pre-approved standard change, only admins edit templates). ADR-0055.

## Rulings (small open points decided during design)

- A template holds: name (unique, 150), optional owner team, risk, impact, optional service, the three plans, up to 20 task titles with a phase each, active flag. `revision` counts edits; a change keeps `template_id` and `template_revision` for reporting only.
- The change form copies the template text on the client (title = template name, risk, impact, plans, owner team when Tugay's staff may use it). The create request names `templateId`; the server then adds the template's tasks as ordinary open tasks of the owner team (no assignee, priority P3) and sets the template's service when it is active. Plans in the request win: a template is a starting text, never a lock.
- An inactive template is refused at create (`change_templates.inactive`, 409) and is not listed for staff. Admins see all templates under `/admin/change-templates`; staff read active ones at `GET /changes/templates`.
- Closing review: `result` (`as_planned`, `with_deviations`, `not_achieved`) is required on every new close. `unplanned_events` text is required when the result is not `as_planned` (`changes.unplanned_events_required`). Older closed changes keep a null result.
- Follow-up actions: up to 10 rows of text (200, the task title limit, so a row fits a task title). A row marked "create task" creates a standalone task (no ticket, no change link, no phase) in the change's owner team, in the same save as the close; the follow-up row keeps the task id. Problem follow-ups use the existing problem link panel of the change; the close dialog does not create problems.
- Review fields are written only by close, never by edit; they are not part of `ChangePlanFingerprint`.
- Report figure `by_result` on the change report: closed changes in the period by result (null results left out).
- A close without `result` is refused (400), never defaulted: the enum default would record `as_planned` silently.
- The admin templates list has no filter toolbar: like announcements, it is a short admin list (at most 200 rows).
- Red-proof of step 1: the unplanned-events rule in `ChangeRequest.Close` failed its domain test when removed.
- Red-proof of step 3: the inactive-template check, the follow-up task creation and the active-only staff list each failed their test when removed.
- Red-proof of step 6: sending `templateId`, the unplanned-events rule and the review card each failed their test when removed.
- The glossary test found "Konum" and "BT" in the outage texts of item 5; fixed on `feature/outage-notice` (`402a9bd3`) before this work.

| # | Step | Check | Status |
|---|------|-------|--------|
| 1 | Domain `ChangeTemplate` (+ tasks), `ChangeResult`, close review on `ChangeRequest`, `ChangeFollowUp` | domain tests green; red with the deviation rule removed | done |
| 2 | EF config + migration `ChangeTemplatesAndReview` | `tools/add-migration.sh`; integration tests run on it | done |
| 3 | Handlers + endpoints: admin list/create/update templates, staff active list, create from template, close with review and follow-ups | integration tests for acceptance 1–7; red-proof | done |
| 4 | Report figure `by_result`; error codes, audit actions, Turkish texts | `TranslationCoverageTests` green; report test | done |
| 5 | `tools/gen-api-types.sh` | exit 0 | done |
| 6 | Frontend: admin templates page, "Şablondan" in the change form, review in the close dialog, review + follow-ups on the change detail, report label | vitest; red-proof | done |
| 7 | Gates | `tools/lint.sh` exit 0; focused tests | done |
| 8 | Phase end | full `tools/test.sh`, `tools/e2e.sh`, `tools/ui-qa.sh` | pending (phase end) |
