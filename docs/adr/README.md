# Architecture Decision Records

Template: `~/.claude/templates/adr-template.md`. File names: `NNNN-kebab-case-title.md`. Accepted ADRs are immutable; a change gets a new ADR that supersedes the old one.

| # | Title | Status | Date |
|---|---|---|---|
| [0001](0001-modular-monolith-clean-architecture.md) | Modular Monolith with Clean Architecture Layers | accepted | 2026-09-26 |
| [0002](0002-postgresql-ef-core.md) | PostgreSQL with EF Core and Npgsql | accepted | 2026-09-26 |
| [0003](0003-single-spa-with-admin-area.md) | One SPA with a Separate `/admin` Area, Same-Origin with the API | accepted | 2026-09-26 |
| [0004](0004-local-identity-cookie-csrf.md) | Local Accounts, Cookie Session and Antiforgery Header | accepted | 2026-09-26 |
| [0005](0005-fixed-roles-single-role-per-user.md) | Fixed Roles, One Role per User | accepted | 2026-09-26 |
| [0006](0006-english-code-turkish-ui-i18n.md) | English Code and URLs, Turkish UI through i18n | accepted | 2026-09-26 |
| [0007](0007-cli-first-admin-setup.md) | First Admin Created by a CLI Command | accepted | 2026-09-26 |
| [0008](0008-frontend-stack.md) | Frontend Stack | accepted | 2026-09-26 |
| [0009](0009-single-ticket-table.md) | One Ticket Table for Incidents and Requests | accepted | 2026-09-26 |
| [0010](0010-asset-lifecycle-and-assignment-consistency.md) | Asset Lifecycle and Assignment Consistency | accepted | 2026-09-26 |
| [0011](0011-ticket-numbering.md) | Ticket Numbering with a Counter Table | accepted | 2026-09-26 |
| [0012](0012-attachment-storage-and-scanning.md) | Attachment Storage and Scanning | accepted | 2026-09-26 |
| [0013](0013-ticket-access-scope.md) | Ticket Access Scope | accepted | 2026-09-26 |
| [0014](0014-worker-process-and-row-leases.md) | Worker Process and Row Leases | accepted | 2026-09-27 |
| [0015](0015-transactional-outbox-and-email-delivery.md) | Transactional Outbox and Email Delivery | accepted | 2026-09-27 |
| [0016](0016-database-email-templates.md) | Database Email Templates | accepted | 2026-09-27 |
| [0017](0017-password-set-links.md) | Password Set Links | accepted | 2026-09-27 |
| [0018](0018-sla-calculation-model.md) | SLA Calculation Model | accepted | 2026-09-27 |
| [0019](0019-knowledge-base.md) | Knowledge Base | accepted | 2026-10-02 |
| [0020](0020-reporting-and-excel-export.md) | Reporting and Excel Export | accepted | 2026-10-02 |
| [0021](0021-coreui-ui-layer.md) | CoreUI Free as the UI Layer | superseded by ADR-0027 | 2026-10-09 |
| [0022](0022-chartjs-charts.md) | Chart.js through CoreUI for Report Charts (amended: `react-chartjs-2`) | accepted | 2026-10-09 |
| [0023](0023-asset-catalog-and-asset-tags.md) | Admin-Managed Device Catalog for Asset Brands and Models | accepted | 2026-10-09 |
| [0024](0024-docker-compose-deployment.md) | Docker Compose Deployment with Shared Data Protection Keys | accepted | 2026-10-09 |
| [0025](0025-backup-and-restore.md) | Nightly Backup of Database, Files and Keys, with an Automated Restore Drill | accepted | 2026-10-09 |
| [0026](0026-coreui-visual-system-and-color-modes.md) | CoreUI Template Visual System and Color Modes | superseded by ADR-0027 | 2026-10-09 |
| [0027](0027-astryx-design-system.md) | Astryx Design System Replaces CoreUI | accepted | 2026-11-10 |
| [0028](0028-incident-device-from-qr-scan.md) | A New Incident May Name Any Reportable Device (QR Scan) | accepted | 2026-11-12 |
| [0029](0029-yearly-asset-tags.md) | Yearly Asset Tags (ASSET-YYYY-NNNN) | accepted | 2026-11-12 |
| [0030](0030-login-method-chosen-in-the-admin-panel.md) | Login Method Chosen in the Admin Panel (Local, Microsoft Entra ID or Active Directory) | superseded by ADR-0063 | 2026-11-12 |
| [0031](0031-tasks-and-changes-as-separate-records.md) | Tasks and Changes as Separate Records with One Combined Work List | accepted | 2026-11-13 |
| [0032](0032-change-approval.md) | Change Approval in Its Own Table with a Plan Fingerprint | accepted | 2026-11-13 |
| [0033](0033-ticket-change-links-and-central-search.md) | Ticket-Change Links and Central Search | accepted | 2026-11-19 |
| [0034](0034-light-problem-management.md) | Light Problem Management | accepted | 2026-11-22 |
| [0035](0035-dotnet-11-and-node-26-runtime.md) | .NET 11 and Node 26 LTS Runtime | accepted | 2026-11-23 |
| [0036](0036-service-catalogue-light-cmdb.md) | Service Catalogue and Light CMDB | accepted | 2026-11-23 |
| [0037](0037-proteone-name-and-compatibility.md) | Proteone Name and Compatibility with TGYSM Installations | accepted | 2026-11-24 |
| [0038](0038-admin-entry-page.md) | Own Entry Page for the Admin Area | accepted | 2026-11-24 |
| [0039](0039-software-licences.md) | Software Licences | accepted | 2026-11-24 |
| [0040](0040-light-release.md) | Light Release | accepted | 2026-11-24 |
| [0041](0041-monitoring-webhook.md) | Signed Monitoring Webhook | accepted | 2026-11-25 |
| [0042](0042-system-settings-and-announcements.md) | General Settings and Announcements in the Admin Area | accepted | 2026-11-25 |
| [0043](0043-no-upgrade-path-from-tgysm.md) | No Upgrade Path from a TGYSM Installation | accepted | 2026-11-25 |
| [0044](0044-satisfaction-rating.md) | Satisfaction Rating on Completed Tickets | accepted | 2026-11-26 |
| [0045](0045-outgoing-mail-settings.md) | Outgoing Mail Settings in the Admin Area | accepted | 2026-11-27 |
| [0046](0046-problem-sla-and-email.md) | Problem SLA and Email | accepted | 2026-11-27 |
| [0047](0047-proteosm-name-and-move.md) | ProteoSM Name and the Move from Proteone | accepted | 2026-11-28 |
| [0048](0048-employee-service-options.md) | Employee Service Options | accepted | 2026-12-03 |
| [0049](0049-service-based-routing.md) | Service-Based Routing | accepted | 2026-12-03 |
| [0050](0050-service-specific-sla-targets.md) | Service-Specific SLA Targets | accepted | 2026-12-03 |
| [0051](0051-sla-escalation.md) | SLA Escalation on Breach | accepted | 2026-12-03 |
| [0052](0052-known-error-suggestion.md) | Known Error Suggestion on the Incident | accepted | 2026-12-04 |
| [0053](0053-bulk-complete-incidents.md) | Bulk Completion of Incidents from a Resolved Problem | accepted | 2026-12-04 |
| [0054](0054-critical-outage.md) | Critical Outage per Service | accepted | 2026-12-04 |
| [0055](0055-change-template-review.md) | Change Templates and Closing Review | accepted | 2026-12-04 |
| [0056](0056-inbound-mail-imap.md) | Inbound Mail Replies over IMAP with a Review Queue | accepted | 2026-12-04 |
| [0057](0057-offsite-backup.md) | Encrypted Off-Server Backup Copies with Alerting | accepted | 2026-12-04 |
| [0058](0058-one-product-name.md) | One Product Name, No Former-Name Compatibility | accepted | 2026-12-04 |
| [0059](0059-trusted-internal-ca.md) | Trust an Internal Certificate Authority for Outbound TLS | accepted | 2026-12-05 |
| [0060](0060-browser-security-headers.md) | Browser Security Headers from the API | accepted | 2026-12-05 |
| [0061](0061-clamav-file-scanner.md) | Scan Uploaded Files with ClamAV | accepted | 2026-12-05 |
| [0062](0062-app-theme-on-neutral.md) | App Theme on Top of the Neutral Theme | accepted | 2026-12-05 |
| [0063](0063-many-login-providers-from-the-database.md) | Many Login Providers at the Same Time, Managed in the Admin Panel | accepted | 2026-12-23 |
