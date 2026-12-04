# ADR-0058: One Product Name, No Former-Name Compatibility

**Date**: 2026-12-04
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

The product was renamed twice: TGYSM to Proteone (ADR-0037), then Proteone to ProteoSM (ADR-0047). Both renames kept a
compatibility layer, because a running installation might have had stored data under the earlier names:

- Data Protection application name `Tgysm` and purposes `Tgysm.*` and `Proteone.*`, so stored secrets stayed readable.
- Monitoring webhook headers `X-Proteone-*`, session claim names `proteone:*`, browser storage keys `proteone-*`.
- `PROTEONE_*` environment variables read while the `PROTEOSM_*` ones were unset (`tools/lib/product-env.sh`, `deploy/compose.yaml`).
- A deploy guard that refused an empty start beside a Proteone data volume, a move procedure and a move drill.
- The dev host `proteone.localhost` still served the app, because Vite accepts every `*.localhost` name.

No installation under an earlier name exists, and none will be moved. The owner decided that every name in the code,
the tools and the local setup is ProteoSM.

## Decision

- Every name the product uses is ProteoSM: Data Protection application name `ProteoSM` and purposes `ProteoSM.*`,
  webhook headers `X-ProteoSM-Timestamp` and `X-ProteoSM-Signature`, session claims `proteosm:*`, storage keys
  `proteosm-theme` and `proteosm.sidebar.narrow`, environment variables `PROTEOSM_*` only.
- The compatibility layer goes: `tools/lib/product-env.sh`, `tools/lib/move-guard.sh`, `tools/deploy.sh --fresh-install`,
  `tools/proteosm-move-drill.sh`, the move section of `docs/operations.md`, the former launchd label cleanup and the
  `proteone-` archive exception in the backup retention.
- The Vite dev server answers another `*.localhost` name with a permanent redirect to `http://proteosm.localhost:5310`.
- Earlier names stay only in history: accepted ADRs, plans, release evidence, applied migrations and the tests of those
  migrations. `FormerProductNameTests` fails when an earlier name (any case; the umbrella brand `ProteONE` excepted)
  appears anywhere else.
- Applied migrations keep their names (`ProteoneBrand`, `ProteoneHistory`); they are never edited.

## Alternatives Considered

### Alternative 1: Keep the compatibility layer
- **Pros**: an installation under an earlier name could still move with its stored secrets readable.
- **Cons**: earlier names stay in code, tools and docs; more code paths to test; confusing for a new reader.
- **Why not**: no such installation exists.

### Alternative 2: Rename the visible names only, keep the stored-data literals
- **Pros**: secrets stored in the local development and pilot databases stay readable.
- **Cons**: `Tgysm` and `Proteone` stay in the code for good, for data that is throw-away.
- **Why not**: the owner asked for one name everywhere; local data can be entered again.

## Consequences

### Positive
- One name in code, tools, docs and the local setup; the guard test keeps it so.
- Less code: no fallback variables, no move guard, no move drill.

### Negative
- Secrets protected under the old purposes in existing local databases (SMTP and directory passwords, licence keys,
  monitoring secrets, waiting account links) can no longer be read; they must be entered again.
- Everyone signed in to a local stack signs in once more; theme and sidebar preferences reset once.
- A monitoring sender that used `X-Proteone-*` headers must switch to `X-ProteoSM-*`.

### Risks
- An installation under an earlier name that was not known about cannot be moved with these tools. Mitigation: the
  last commit before this decision still holds the move tools (ADR-0047).
