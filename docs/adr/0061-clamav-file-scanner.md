# ADR-0061: Scan Uploaded Files with ClamAV

**Date**: 2026-12-05
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Ticket attachments go through `IFileScanner` before anyone can download them: `TicketAttachment.MarkScanned` sets
`Clean` or `Rejected`, and the download query returns only `Clean` files. The only implementation is
`DevelopmentFileScanner`, which returns `true` for every file, and `DependencyInjection.cs` registers it in every
environment. So a server install accepts any file that passes the type and size checks (`AttachmentTypes`), and
the scan status says `Clean` without a scan. The 2026-12-05 review listed this as a P2 finding.

Employees upload files that IT staff open on their own computers. Client antivirus is the only check today, and
the type allow-list does not stop a harmful Office document or PDF.

## Decision

Accepted by Tugay İLTUŞ on 2026-12-05 and built in commit `f9041a1c`:

- Add `ClamAvFileScanner` in `ProteoSM.Infrastructure/Files/FileScanning.cs`. It streams the stored file to a `clamd` daemon over
  TCP with the `INSTREAM` command and reads the verdict (`stream: OK` is clean, `... FOUND` is rejected).
- Settings `FileScanning:Mode` (`None` or `ClamAv`) and `FileScanning:ClamAv:Host`, `Port` (3310),
  `TimeoutSeconds` (30). Development defaults to `None` (`NoFileScanner`, the old development scanner renamed).
  Outside Development the mode must be set explicitly, so an install chooses "no scanning" on purpose; options
  validation fails the API and the Worker at startup when it is missing, or when `ClamAv` has no host. In
  `deploy/compose.yaml` the mode comes from `FILE_SCAN_MODE` in `deploy/.env` (required; `.env.example` has `None`).
- Fail closed: when `clamd` does not answer, the upload is refused with a new error code
  (`attachments.scan_unavailable`, HTTP 503, Turkish text in `errors.json`), not stored as `Clean`; the stored
  files of the refused comment are deleted. `GET /api/v1/health` sends a `PING` and reports `degraded` when
  `clamd` does not answer `PONG`.
- `deploy/compose.yaml` gets an optional `clamav` service (official `clamav/clamav` image, own signature volume,
  internal network only, health check `clamdcheck.sh`), started through the Compose profile `clamav` so small
  installs can leave it out.
- No new NuGet package: the `INSTREAM` protocol is a few lines over `TcpClient`.

## Alternatives Considered

### Alternative 1: Keep no server-side scan
- **Pros**: no extra container (ClamAV needs about 1–1.5 GB of memory for its signatures), nothing to update.
- **Cons**: the `Clean` status is not true; harmful files reach IT staff through a trusted tool.
- **Why not**: acceptable for the pilot only, as a documented gap, not for a general install.

### Alternative 2: A client library such as nClam
- **Pros**: tested protocol code.
- **Cons**: one more dependency for a small protocol; the library has had long gaps between releases.
- **Why not**: the protocol is small enough to own and test against a real `clamd` in the contract tests.

### Alternative 3: A cloud scanning API
- **Pros**: no local memory cost, broad engine coverage.
- **Cons**: ticket files leave the company network; needs an outbound connection and a contract.
- **Why not**: ProteoSM is single-company and on-premises; sending attachments out changes its privacy posture.

## Consequences

### Positive
- The `Clean` status means a scan took place; the download rule already in place starts to protect users.
- An install that has no scanner says so in its configuration instead of by default.

### Negative
- One more container to run and update, with a large memory footprint.
- Uploads wait for the scan; large files take longer.

### Risks
- Fail closed blocks every upload while `clamd` is down or reloading signatures; the health check and the
  operator manual must cover it.
- Signature updates need outbound access from the `clamav` container (or a local mirror).
- Existing attachments stay `Clean` without a scan; a one-time rescan job is a separate decision.

## Amendment 2026-12-05

An install turns the scanner on with `FILE_SCAN_MODE=ClamAv` and `COMPOSE_PROFILES=clamav` in `deploy/.env`, so
`tools/deploy.sh`, `tools/restore.sh` and every `tools/compose.sh` call include the `clamav` service.
