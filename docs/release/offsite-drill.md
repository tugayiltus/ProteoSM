# Off-server backup drill

Run by `tools/offsite-drill.sh` on 2026-12-04T12:00:45Z at commit `4c7f4be0` (images `proteosm-*:latest`). ADR-0057; procedure: `docs/operations.md`. Throw-away Compose project `proteosm-offsite-drill` with `versity/versitygw:latest` (S3) and `atmoz/sftp:latest` (SFTP), removed at the end.

Restore from the S3 copy (download, SHA-256 check, decryption, `tools/restore.sh --force` with migrate and health wait): 28 s on this machine, with an almost empty database.

## Checks

| Check | Expected | Actual | Result |
|---|---|---|---|
| tools/backup-key.sh writes an owner-only key file | 600 | 600 | pass |
| S3: nightly run exit code | 0 | 0 | pass |
| S3: both jobs reported without error | Backup=ok BackupOffsite=ok | Backup=ok BackupOffsite=ok | pass |
| S3: copies on the target (expired copy deleted) | proteosm-20261204-115857.tar.gz.age | proteosm-20261204-115857.tar.gz.age | pass |
| S3: the copy is age-encrypted | age-encryption.org/v1 | age-encryption.org/v1 | pass |
| S3: decrypted copy has the archive's SHA-256 | bd05b9f6dd9de2f84d1cb12b7ce281273b4d8be6c44c875de18bb130ed67a3f2 | bd05b9f6dd9de2f84d1cb12b7ce281273b4d8be6c44c875de18bb130ed67a3f2 | pass |
| S3: tools/restore-offsite.sh latest --force exit code | 0 | 0 | pass |
| S3: restored database has the row written before the backup | 1 | 1 | pass |
| S3: fetch with another age key | refused | refused | pass |
| S3: fetch of a changed copy (SHA-256 check) | refused | refused | pass |
| S3 wrong secret: nightly run fails | 1 | 1 | pass |
| S3 wrong secret: reported | Backup=ok BackupOffsite=error | Backup=ok BackupOffsite=error | pass |
| No public key: nightly run fails | 1 | 1 | pass |
| No public key: reported error | BACKUP_AGE_RECIPIENT is not set | BACKUP_AGE_RECIPIENT is not set | pass |
| SFTP: nightly run exit code | 0 | 0 | pass |
| SFTP: both jobs reported without error | Backup=ok BackupOffsite=ok | Backup=ok BackupOffsite=ok | pass |
| SFTP: copies on the target (expired copy deleted) | proteosm-20261204-120009.tar.gz.age | proteosm-20261204-120009.tar.gz.age | pass |
| SFTP: the copy is age-encrypted | age-encryption.org/v1 | age-encryption.org/v1 | pass |
| SFTP: decrypted copy has the archive's SHA-256 | c9c18f3a011b48e72292369bc92b62cd9ee20e967caabd82ca10b4322dbe232f | c9c18f3a011b48e72292369bc92b62cd9ee20e967caabd82ca10b4322dbe232f | pass |
| SFTP wrong host key: nightly run fails | 1 | 1 | pass |
| SFTP wrong host key: reported | Backup=ok BackupOffsite=error | Backup=ok BackupOffsite=error | pass |
| SFTP without host key: nightly run fails | 1 | 1 | pass |
| SFTP without host key: reported error | BACKUP_OFFSITE_KNOWN_HOSTS is not set | BACKUP_OFFSITE_KNOWN_HOSTS is not set | pass |

Result: **all checks passed**.
