# ADR-0060: Browser Security Headers from the API

**Date**: 2026-12-05
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

The 2026-12-05 review found no Content-Security-Policy, no frame protection and no Referrer-Policy on any response.
nginx (ADR-0024) adds no headers, and the API set `X-Content-Type-Options` only on report exports and attachment
downloads. The session cookie is `SameSite=Strict` (ADR-0004), which lowers the clickjacking risk, but a second layer
against script injection and framing was missing.

The API serves both entry pages and the static build (ADR-0003, ADR-0038), so one place can cover pages, files, API
results and API errors.

## Decision

`SecurityHeadersMiddleware` (`backend/src/ProteoSM.Api/Http/`) is the first middleware. It sets the headers when the
response starts, so the exception handler cannot clear them:

- `Content-Security-Policy: default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self'
  data: blob:; font-src 'self'; connect-src 'self'; object-src 'none'; base-uri 'self'; frame-ancestors 'none'`
- `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: same-origin`

To allow scripts from the site only:

- The inline color-mode script of `index.html` and `admin/index.html` moves to `frontend/public/color-mode.js`. It
  stays a classic blocking script, so the stored mode still applies before the first paint.
- Zod runs with `z.config({ jitless: true })` (`frontend/src/app/zodConfig.ts`, first import of both entries). Zod 4
  otherwise probes `new Function` when it builds an object schema, and the policy reports a violation on every page.

`style-src` keeps `'unsafe-inline'`: the Astryx runtime inserts `<style>` elements. `SecurityHeadersTests` checks the
headers on an entry page, the admin entry, an API result, an unknown API route and an anonymous 401.

## Alternatives Considered

### Alternative 1: Headers in nginx
- **Pros**: No application change; one config file.
- **Cons**: Not active in development, tests or the image smoke run; `add_header` is dropped on error responses
  unless `always` is set, and is reset by any nested `add_header`.
- **Why not**: A header that no test sees can be lost without notice.

### Alternative 2: Nonce- or hash-based style-src
- **Pros**: Removes `'unsafe-inline'` for styles.
- **Cons**: The Astryx runtime creates its own style elements and has no nonce option; a hash list breaks on every
  library update.
- **Why not**: Not possible with the current design system; revisit when Astryx supports a nonce.

## Consequences

### Positive
- Framing by another site is refused; injected inline or remote scripts do not run.
- Pages, files and API results carry the same headers in every environment, and a test fails if they go missing.

### Negative
- `style-src 'unsafe-inline'` remains: an injected style can still change the look of a page.
- A new external resource (font, image host, analytics) needs a policy change first.

### Risks
- A library that adds `eval` or an inline script breaks silently in the browser. E2E and `tools/ui-qa.sh` run on the
  Vite preview server, which does not send the policy, so they do not see it. Mitigation: after a frontend dependency
  update, open the build served by the API and check the console for policy violations.
