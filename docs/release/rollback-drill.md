# Rollback drill

Run by `tools/rollback-drill.sh` on 2026-12-02T21:29:04Z: N-1 `faddf0f33b428a6f00792a5b55039c255d2e90b4^` (images `proteosm-*:e4a1c364`), N `6d64599e`. Procedure: `docs/operations.md`, "Rollback". Throw-away Compose project `proteosm-rollback-drill`, removed at the end.

Steps: (1) N-1 stack, `setup-admin`, `seed-pilot --scale 0.2` (Pilot environment), `tools/lib/proteosm_drill.py seed`, N-1 `tools/backup.sh`; (2) N `migrate` with API and Worker stopped; (3) N-1 images start on the N schema; (4) N-1 `tools/restore.sh --force` of the pre-update archive.

## Migrations between N-1 and N

Added: 1. Destructive (`DropColumn`, `DropTable`, `Rename*`, `AlterColumn`, `DropIndex`, `DropForeignKey`, raw `Sql` with `DROP`/`ALTER`/`RENAME`/`DELETE`/`TRUNCATE`, in `Up()` only): none.
Compatibility: **expand-only**. A code-only rollback (start the N-1 images) is possible.

Times: N migrate 4 s; N-1 restore (with safety backup, migrate and health wait) 28 s.

## Checks

| Check | Expected | Actual | Result |
|---|---|---|---|
| N-1 before the update: seeded-data checks pass (failed checks) | 0 | 0 | pass |
| N-1 before the update: check script exit code | 0 | 0 | pass |
| pre-update archive written | yes | yes | pass |
| N migrate on the N-1 database (exit code) | 0 | 0 | pass |
| N-1 API healthy on the N schema | healthy | healthy | pass |
| N-1 on the N schema: seeded-data checks pass (failed checks) | 0 | 0 | pass |
| N-1 on the N schema: check script exit code | 0 | 0 | pass |
| N-1 tools/restore.sh --force of the pre-update archive (exit code) | 0 | 0 | pass |
| N-1 API healthy after the restore | healthy | healthy | pass |
| N-1 after the restore: seeded-data checks pass (failed checks) | 0 | 0 | pass |
| N-1 after the restore: check script exit code | 0 | 0 | pass |

Result: **all checks passed**.
