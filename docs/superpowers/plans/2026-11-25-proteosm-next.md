# ProteoSM — Next Work

Owner: Tugay İLTUŞ. Only work queue. Finished plans are in the Git history; decisions are in `docs/adr/`.

**Product goal:** a service management tool in the style of ServiceNow for small and medium teams, without its complexity. Easy, useful, outcome-focused. A feature that needs training or a workflow engine is out; no new module unless the owner asks for it. Polish what exists before adding.

Rules kept: moving a screen never changes a right (ADR-0038). The software list stays in the user application because IT staff maintain it.

## Waits for the owner

- Sign-in test with a real Entra tenant and a real Active Directory (backlog operations A).
- Real off-server target (S3 bucket or SFTP host) and the age key pair for the first install (ADR-0057; procedure in `docs/operations.md`).
- Host sizing after the pilot.
- Signing off-server copies: decided 2026-12-04 to stay unsigned for now; revisit after the pilot (ADR-0057 amendment).

## Done on 2026-12-04 (branch `feature/docs-and-speed`)

- Test speed-up: API tests in 4 parallel collections, EF command log off (about 13 min to 8 min).
- User guide refresh: desktop only, phone sections removed, new shots (rating, service options, change templates,
  outage, inbound mail settings, login method), all 71 shots retaken; the pilot seed holds examples of those modules.
- Installation guide for the operator: `docs/installation-guide.md` (Turkish).

## Done on 2026-12-05 (branch `feature/guide-missing-shots`)

- Guide shots of service SLA targets, email template preview, Gelen e-postalar queue and one message, bulk completion,
  Profilim, Yazılımlarım, Yazılımlar and a report drill-down list; SLA eskalasyonu shows the Genel ayarlar shot.
- Pilot seed: two VPN service SLA targets (7/24), a global SLA escalation contact and two mails in the review queue.

## Done on 2026-12-05 (branch `feature/review-fixes`)

- Review fixes: security headers (ADR-0060), CI API contract check, record load errors with a way back, report
  drill-down breadcrumb names its figure, warnings for secrets that no longer decrypt, ClamAV scanner proposed (ADR-0061).
- List rows open their record from the number, tag or name; linked devices, licence device seats and skipped
  incidents of a bulk completion link to their record. The app theme underlines links.
- Guide: asset tag format and import columns corrected, label printing and QR scanning described, list texts say
  the number or name opens the record; shots of Giriş, Şifremi unuttum and the label page added to the shot list.

## Done on 2026-12-06 (branches `feature/db-pool-limit`, `feature/risk-fixes`)

- Database pool capped per process (`DB_POOL_SIZE`, default 40); the capacity run passes at 5x.
- `EMAIL_BATCH_SIZE` in `deploy/.env` sets the send batch; the template turns the ClamAV scan on, the drills turn it off.
- Guide shots of Şifre belirle and the first sign-in password change.
- Mail backlog: the 5x capacity backlog drains at the EmailSender ceiling (about 1000 a minute); in production the SMTP relay limits first (one session per mail; Microsoft 365: 30 a minute, 10,000 recipients a day per mailbox). Operations manual and installation guide name the limit; no code change.
- The kept E2E failures of 2026-12-05 (`work-list`, `navigation`, `mobile-360`) ran between `c456ff74` (open column removed) and `951e587e` (tests open records from the number): both waited for the removed "Aç" link. Not a product fault.

## Done on 2026-12-06 and 2026-12-07 (PR #8, #9, #10)

- Admin panel review fixes: the default intake team cannot be deactivated or lose its flag (409 `teams.is_intake`);
  user and team deactivation show their impact (open tickets, pending approvals, escalation teams, members);
  `AdminAccessTests` calls every `/api/v1/admin` endpoint as IT staff and employee and expects 403; SLA policy,
  general settings and email templates ask before leaving with unsaved changes.
- `capabilities.md`, the admin guide pages and `combined.pdf` describe those changes.
- `docs/release/acceptance.md` maps the phase 7–9 criteria A1–A9 to the tests that prove them; all nine pass.

## Done on 2026-12-23 (PR #24, `feature/dynamic-multi-authentication`)

- Several login providers at the same time (Local, Entra ID, LDAP, OpenID Connect), routed by email domain (ADR-0063).
  Plan: `docs/superpowers/plans/2026-12-22-dynamic-multi-authentication.md`.
- Installation guide, architecture document, user guide and PDF describe the new pages. `tools/dashboard.sh` added.
- Open: sign-in against a real Entra ID tenant and a real Active Directory is not tested.
- Open, minor: the "unique id attribute in use" check in `UpdateAuthProvider` runs before the lock, so a first link made
  in the same moment is not seen. Renaming an enabled provider also runs its connection test, so a rename is refused
  while the directory is down.

## Open check

- One E2E run on 2026-11-25 stayed on the login page after a successful sign-in (`frontend/e2e/tasks.spec.ts`, `mobile-360`). Cause unknown; not seen since. `tools/e2e.sh` keeps the trace and the API, Worker and preview logs of a failed test in `tmp/e2e-failures/`, so the next occurrence can be diagnosed.
- One full `tools/test.sh` run on 2026-12-04 failed `ReportsPage.test.tsx` "keeps the filter panel visible on every tab": the "Yeniden dene" button did not show within 3 s after ten tab changes. It passed alone three times and in a second full run. Load-dependent; watch for a repeat.
- One full `tools/e2e.sh` run on 2026-12-04 failed `frontend/e2e/ratings.spec.ts` on `mobile-360`: the "Tamamla" dialog stayed open after "Onayla". The trace was lost; 16 repeated runs and the next full run passed. Cause unknown; keep the trace of the next failure.
