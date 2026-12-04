# ProteoSM — Next Work

Owner: Tugay İLTUŞ. Only work queue. Finished plans are in the Git history; decisions are in `docs/adr/`.

**Product goal:** a service management tool in the style of ServiceNow for small and medium teams, without its complexity. Easy, useful, outcome-focused. A feature that needs training or a workflow engine is out; no new module unless the owner asks for it. Polish what exists before adding.

Rules kept: moving a screen never changes a right (ADR-0038). The software list stays in the user application because IT staff maintain it.

## Waits for the owner

- Sign-in test with a real Entra tenant and a real Active Directory (backlog operations A).
- Real off-server target (S3 bucket or SFTP host) and the age key pair for the first install (ADR-0057; procedure in `docs/operations.md`).
- Host sizing after the pilot.
- Signing off-server copies: `age` does not prove who wrote a copy (ADR-0057 risks). Open decision.

## Queued (2026-12-04)

1. User guide refresh: every page current, missing features and screenshots added, desktop screenshots only, no mobile sections.
2. Installation guide for the operator: what is needed and which files and settings to fill in. Last, after the other work.

## Open check

- One E2E run on 2026-11-25 stayed on the login page after a successful sign-in (`frontend/e2e/tasks.spec.ts`, `mobile-360`). Cause unknown; not seen since.
