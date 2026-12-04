# ADR-0055: Change Templates and Closing Review

**Date**: 2026-12-04
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Repeated changes (server patches, printer swaps) are typed again each time, and their task lists drift. A closed change records only the outcome (`successful`, `rolled_back`, `failed`); it does not say whether the change reached its goal as planned, what went wrong, or what the team must do next. Backlog item 7 asks for both. Owner decisions 2026-12-04: the single admin approval stays (ADR-0020 flow), no pre-approved standard change, only admins edit templates.

## Decision

- New tables `change_templates` and `change_template_tasks`: unique name (150), optional owner team, risk, impact, optional service, the three plans, up to 20 phase tasks, active flag, `revision` that counts edits. Admins manage them at `/admin/change-templates` (`GET`/`POST`/`PUT /api/v1/admin/change-templates`); staff read active ones at `GET /api/v1/changes/templates`.
- The change form copies the template text on the client. The create request names `templateId`; the server adds the template's tasks as open owner-team tasks (P3, no assignee) and sets the template's service when it is active. The change keeps `template_id` and `template_revision` for reporting. An inactive template is refused (`change_templates.inactive`, 409). A template never locks the plan: the request text wins, and the change still goes through approval.
- Close takes a review: `result` (`as_planned`, `with_deviations`, `not_achieved`) is required; `unplanned_events` is required unless `as_planned` (`changes.unplanned_events_required`). Up to 10 follow-up actions (200 characters each) go to `change_follow_ups`; a row may open a standalone task in the owner team in the same save. Older closed changes keep a null result.
- The change report gains `by_result`.
- Commits: `364e261b` (backend, API, migration `ChangeTemplatesAndReview`), `d43bd62a` (frontend).

## Alternatives Considered

### Alternative 1: Pre-approved standard changes from a template
- **Pros**: Routine changes skip the approval wait; closer to ITIL standard change.
- **Cons**: Needs template approval, a risk ceiling and audit of who may use it; a wrong template bypasses review.
- **Why not**: Owner kept the single admin approval for now.

### Alternative 2: Store the review in the closing note text
- **Pros**: No schema change.
- **Cons**: Cannot be reported or required by rule; follow-ups cannot open tasks.
- **Why not**: The report figure and the follow-up tasks need structured fields.

### Alternative 3: Create the template tasks on the client
- **Pros**: No server-side template logic at create.
- **Cons**: Many requests, partial results on failure, the template link not recorded.
- **Why not**: One save on the server keeps the change and its tasks consistent.

## Consequences

### Positive
- Repeated changes start from one maintained text and task list.
- Every new close states its result; deviations and follow-ups are reportable and become tasks.

### Negative
- Editing a template does not change changes already created from it (`template_revision` shows which edit they used).
- One more required field in the close dialog.

### Risks
- A template service that is later deactivated is skipped silently at create; the person sets the service by hand.
