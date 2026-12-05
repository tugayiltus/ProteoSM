# ADR-0059: Trust an Internal Certificate Authority for Outbound TLS

**Date**: 2026-12-05
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

The API and the Worker open TLS connections to servers inside the customer network: SMTP and IMAP
through MailKit (ADR-0056), LDAPS and LDAP StartTLS through `Novell.Directory.Ldap.NETStandard`. Many
companies sign these servers with their own certificate authority (internal CA). The images trust
only the public roots from the Debian `ca-certificates` package, and `deploy/compose.yaml` has no
way to add a root. A server with an internal CA certificate therefore fails the connection test with
`email_settings.tls_failed` or a directory connection error, and the operator has no setting to fix it.

A live simulation of the production stack on 2026-12-04 showed this. It also showed that MailKit
checks certificate revocation, so the CRL address in the server certificate must be reachable from the
containers. That stack made the mail server, the LDAPS directory and the Entra authority work by
setting `SSL_CERT_FILE` to a bundle of the system roots plus the test CA. .NET on Linux reads that
variable through OpenSSL, so `SslStream`, MailKit, the LDAP client and `HttpClient` all used the
extra root without code changes.

## Decision

- An optional file `trusted-ca.pem` in its own folder `deploy/trusted-ca` holds one or more PEM CA
  certificates. The folder is separate from `deploy/certs`, because that folder holds the nginx private
  key, which the API and Worker must not see.
- `deploy/compose.yaml` mounts `deploy/trusted-ca` read-only at `/trusted-ca` into `migrate`, `api` and
  `worker`.
- The entrypoint `deploy/docker/trust-ca.sh` of the API and Worker images checks for the file at start.
  When it exists, the entrypoint writes a bundle of `/etc/ssl/certs/ca-certificates.crt` plus the file
  into a temporary folder the non-root user can write, sets `SSL_CERT_FILE` to it, logs the number of
  added certificates, and starts the application. A file without a PEM certificate stops the container
  with a clear message. Without the file, nothing changes.
- Certificate revocation checks stay on. The installation guide states that the CRL address must be
  reachable (commit `fdd67787`).
- `docs/installation-guide.md` and `docs/operations.md` describe the file. The container log line
  `trust-ca: trusting N certificate(s)` shows that it was read.

## Alternatives Considered

### Alternative 1: Run `update-ca-certificates` in the image
- **Pros**: Uses the standard Debian way; no environment variable.
- **Cons**: Needs root at start or a rebuilt image per customer. The images run as a non-root user.
- **Why not**: A per-customer image breaks the "same image everywhere" release flow, and root at start
  weakens the container hardening.

### Alternative 2: A setting that turns off certificate checks for one server
- **Pros**: Simple for the operator; works without the CA file.
- **Cons**: Accepts any certificate, so a man-in-the-middle can read mail and directory passwords.
- **Why not**: It trades a setup step for a real security hole.

### Alternative 3: A setting that turns off only the revocation check
- **Pros**: Fixes the case where the CRL address is not reachable.
- **Cons**: A revoked server certificate is then accepted without warning.
- **Why not**: The CRL reachability is a network rule the customer can open; keep the check until a
  customer shows it cannot.

## Consequences

### Positive
- Internal mail servers and domain controllers with internal CA certificates work without code
  changes in the mail and directory clients.
- One file covers SMTP, IMAP, LDAPS and any other outbound HTTPS call.

### Negative
- The images get an entrypoint script, a new moving part at container start.
- An added root is trusted for every outbound connection, not only for the internal servers.

### Risks
- A wrong file stops the API and Worker. Mitigation: the entrypoint names the file in its message, and
  `tools/deploy.sh` waits for health as before. An expired root breaks only the connections to servers
  it signed.
- Future .NET versions could stop reading `SSL_CERT_FILE`. Mitigation: the image smoke test
  (`tools/ci-image-smoke.sh`) adds a throw-away CA and checks that the API and Worker processes run with
  it in `SSL_CERT_FILE`. The live simulation showed that .NET reads the variable; a .NET upgrade that
  changes this needs the same simulation again.
