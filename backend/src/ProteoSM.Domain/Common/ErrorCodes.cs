namespace ProteoSM.Domain.Common;

/// <summary>
/// Stable error codes returned by the API. Every constant needs a Turkish text in
/// frontend/src/shared/i18n/locales/tr/errors.json (checked by TranslationCoverageTests).
/// </summary>
public static class ErrorCodes
{
    public const string NotFound = "common.not_found";
    public const string Forbidden = "common.forbidden";
    public const string Unexpected = "common.unexpected";
    public const string Duplicate = "common.duplicate";
    public const string ReferenceInactive = "common.reference_inactive";

    public const string ValidationFailed = "validation.failed";
    public const string Required = "validation.required";
    public const string TooLong = "validation.too_long";
    public const string InvalidEmail = "validation.invalid_email";
    public const string InvalidValue = "validation.invalid";

    public const string ConcurrencyConflict = "concurrency.conflict";

    public const string Unauthenticated = "auth.unauthenticated";
    public const string InvalidCredentials = "auth.invalid_credentials";
    public const string PasswordChangeRequired = "auth.password_change_required";
    public const string CsrfInvalid = "auth.csrf_invalid";
    public const string CurrentPasswordInvalid = "auth.current_password_invalid";
    public const string PasswordPolicy = "auth.password_policy";
    public const string PasswordSameAsOld = "auth.password_same_as_old";
    public const string RateLimited = "auth.rate_limited";
    public const string TokenInvalid = "auth.token_invalid";

    public const string SetupAlreadyCompleted = "setup.already_completed";

    public const string EmailTaken = "users.email_taken";
    public const string LastAdmin = "users.last_admin";

    public const string DepartmentNameTaken = "departments.name_taken";
    public const string ApproverInvalid = "departments.approver_invalid";

    public const string LocationNameTaken = "locations.name_taken";
    public const string LocationCycle = "locations.cycle";
    public const string LocationHasActiveChildren = "locations.has_active_children";

    public const string AssetInvalidTransition = "assets.invalid_transition";
    public const string AssetTagTaken = "assets.tag_taken";
    public const string AnnouncementInvalidPeriod = "announcements.invalid_period";
    public const string MonitoringUnauthorized = "monitoring.unauthorized";
    public const string MonitoringSourceUnusable = "monitoring.source_unusable";
    public const string MonitoringNameTaken = "monitoring.name_taken";
    public const string MonitoringRequesterInvalid = "monitoring.requester_invalid";

    public const string ReleaseInvalidTransition = "releases.invalid_transition";
    public const string ReleaseClosed = "releases.closed";
    public const string ReleaseOpenChanges = "releases.open_changes";
    public const string ReleaseChangeFinished = "releases.change_finished";
    public const string ReleaseChangeTaken = "releases.change_taken";
    public const string ReleaseOwnerTeamNotAllowed = "releases.owner_team_not_allowed";
    public const string ReleaseOwnerNotInTeam = "releases.owner_not_in_team";

    public const string SoftwareNameTaken = "licences.software_name_taken";
    public const string SoftwareInactive = "licences.software_inactive";
    public const string LicenceOwnerTeamInactive = "licences.owner_team_inactive";
    public const string LicenceKeyUnreadable = "licences.key_unreadable";
    public const string LicenceFull = "licences.full";
    public const string LicenceExpired = "licences.expired";
    public const string LicenceQuantityBelowUse = "licences.quantity_below_use";
    public const string LicenceKindMismatch = "licences.kind_mismatch";
    public const string LicenceTargetNotAssignable = "licences.target_not_assignable";
    public const string LicenceAlreadyAssigned = "licences.already_assigned";

    public const string AssetSerialTaken = "assets.serial_taken";
    public const string AssetUserInactive = "assets.user_inactive";
    public const string AssetRequestMismatch = "assets.request_mismatch";
    public const string AssetCatalogDuplicate = "assets.catalog_duplicate";
    public const string AssetModelInactive = "assets.model_inactive";
    public const string ImportCatalogMissing = "assets.import_catalog_missing";
    public const string TicketAssetNotAssignedToRequester = "tickets.asset_not_assigned_to_requester";
    public const string AuthMethodNotTested = "auth.method_not_tested";
    public const string AuthDirectoryUnavailable = "auth.directory_unavailable";
    public const string AuthNoLocalPassword = "auth.no_local_password";
    public const string AuthLdapBindFailed = "auth.ldap_bind_failed";
    public const string AuthEntraTenantNotFound = "auth.entra_tenant_not_found";
    public const string AuthEntraClientInvalid = "auth.entra_client_invalid";
    public const string AuthEntraSecretInvalid = "auth.entra_secret_invalid";
    public const string AuthLdapCertificateInvalid = "auth.ldap_certificate_invalid";
    public const string AuthLdapBaseDnNotFound = "auth.ldap_base_dn_not_found";
    public const string AuthLdapUniqueIdNotPermanent = "auth.ldap_unique_id_not_permanent";
    public const string AuthOidcAddressRefused = "auth.oidc_address_refused";
    public const string AuthOidcDiscoveryFailed = "auth.oidc_discovery_failed";
    public const string AuthOidcIssuerMismatch = "auth.oidc_issuer_mismatch";
    public const string AuthOidcClientInvalid = "auth.oidc_client_invalid";
    public const string AuthProviderNotTested = "auth_providers.not_tested";
    public const string AuthProviderDomainInvalid = "auth_providers.domain_invalid";
    public const string AuthProviderDomainDefaultTaken = "auth_providers.domain_default_taken";
    public const string AuthProviderAlternativeNotConfirmed = "auth_providers.alternative_not_confirmed";
    public const string AuthProviderNameTaken = "auth_providers.name_taken";
    public const string AuthProviderEnabled = "auth_providers.enabled";
    public const string AuthProviderNoLocalAdmin = "auth_providers.no_local_admin";
    public const string AuthProviderBuiltIn = "auth_providers.built_in";
    public const string AuthProviderUniqueIdInUse = "auth_providers.unique_id_in_use";
    public const string AuthProviderEmailClaimUnverifiable = "auth_providers.email_claim_unverifiable";
    public const string TicketAssetNotReportable = "tickets.asset_not_reportable";

    public const string EmailSettingsNotTested = "email_settings.not_tested";
    public const string EmailSettingsPlainTextLogin = "email_settings.plain_text_login";
    public const string EmailSettingsNotConfigured = "email_settings.not_configured";
    public const string EmailSettingsPasswordMissing = "email_settings.password_missing";
    public const string EmailSettingsConnectFailed = "email_settings.connect_failed";
    public const string EmailSettingsTlsFailed = "email_settings.tls_failed";
    public const string EmailSettingsAuthFailed = "email_settings.auth_failed";
    public const string EmailSettingsSenderRejected = "email_settings.sender_rejected";
    public const string EmailSettingsRecipientRejected = "email_settings.recipient_rejected";
    public const string EmailSettingsTimeout = "email_settings.timeout";
    public const string EmailSettingsSendFailed = "email_settings.send_failed";
    public const string EmailSettingsHostNotAllowed = "email_settings.host_not_allowed";

    public const string InboundMailPlainText = "inbound_mail.plain_text";
    public const string InboundMailNotTested = "inbound_mail.not_tested";
    public const string InboundMailNotConfigured = "inbound_mail.not_configured";
    public const string InboundMailPasswordMissing = "inbound_mail.password_missing";
    public const string InboundMailConnectFailed = "inbound_mail.connect_failed";
    public const string InboundMailAuthFailed = "inbound_mail.auth_failed";
    public const string InboundMailFolderNotFound = "inbound_mail.folder_not_found";
    public const string InboundMailTimeout = "inbound_mail.timeout";
    public const string InboundMailHostNotAllowed = "inbound_mail.host_not_allowed";
    public const string InboundMessageHandled = "inbound_mail.message_handled";

    public const string ImportInvalidHeader = "imports.invalid_header";
    public const string ImportEncoding = "imports.encoding";
    public const string ImportFileTooLarge = "imports.file_too_large";
    public const string ImportTooManyRows = "imports.too_many_rows";
    public const string ImportHasErrors = "imports.has_errors";
    public const string ImportDuplicateInFile = "imports.duplicate_in_file";
    public const string ImportStatusNotAllowed = "imports.status_not_allowed";
    public const string ImportLocationNotFound = "imports.location_not_found";
    public const string ImportLocationAmbiguous = "imports.location_ambiguous";
    public const string ImportDepartmentNotFound = "imports.department_not_found";

    public const string TicketInvalidTransition = "tickets.invalid_transition";
    public const string TicketNoIntakeTeam = "tickets.no_intake_team";
    public const string ServiceOptionTypeMismatch = "tickets.service_option_type_mismatch";
    public const string ServiceOptionInactive = "tickets.service_option_inactive";
    public const string TicketHoldNoteRequired = "tickets.hold_note_required";
    public const string TicketApprovalPending = "tickets.approval_pending";
    public const string TicketResolutionRequired = "tickets.resolution_required";
    public const string TicketOutcomeRequired = "tickets.outcome_required";
    public const string TicketRelatedRequestRequired = "tickets.related_request_required";
    public const string TicketApprovalRequired = "tickets.approval_required";
    public const string TicketCancelReasonRequired = "tickets.cancel_reason_required";
    public const string TicketAlreadyAssigned = "tickets.already_assigned";
    public const string TicketAssigneeNotInTeam = "tickets.assignee_not_in_team";
    public const string TaskInvalidTransition = "tasks.invalid_transition";
    public const string TaskResultRequired = "tasks.result_required";
    public const string TaskCancelReasonRequired = "tasks.cancel_reason_required";
    public const string TaskHoldNoteRequired = "tasks.hold_note_required";
    public const string TaskAssigneeNotInTeam = "tasks.assignee_not_in_team";
    public const string TaskAlreadyClaimed = "tasks.already_claimed";
    public const string TaskOneLinkOnly = "tasks.one_link_only";

    public const string ChangeInvalidTransition = "changes.invalid_transition";
    public const string ChangeNotReady = "changes.not_ready";
    public const string ChangeEndBeforeStart = "changes.end_before_start";
    public const string ChangePlanLocked = "changes.plan_locked";
    public const string ChangeOpenTasks = "changes.open_tasks";
    public const string ChangeVerificationRequired = "changes.verification_required";
    public const string ChangeBackoutRequired = "changes.backout_required";
    public const string ChangeSelfApproval = "changes.self_approval";
    public const string ChangeApprovalNotPending = "changes.approval_not_pending";
    public const string ChangePhaseNotActive = "changes.phase_not_active";
    public const string ChangeOwnerNotInTeam = "changes.owner_not_in_team";
    public const string ChangeCalendarRange = "changes.calendar_range";
    public const string ChangeTicketLinkExists = "changes.ticket_link_exists";
    public const string ChangeTicketLinkKindInvalid = "changes.ticket_link_kind_invalid";
    public const string ChangeTicketLinkCancelled = "changes.ticket_link_cancelled";
    public const string ChangeUnplannedEventsRequired = "changes.unplanned_events_required";
    public const string ChangeTemplateInactive = "change_templates.inactive";
    public const string ChangeTemplateNameTaken = "change_templates.name_taken";

    public const string ProblemInvalidTransition = "problems.invalid_transition";
    public const string ProblemClosed = "problems.closed";
    public const string ProblemOwnerTeamNotAllowed = "problems.owner_team_not_allowed";
    public const string ProblemOwnerNotInTeam = "problems.owner_not_in_team";
    public const string ProblemTicketNotIncident = "problems.ticket_not_incident";
    public const string ProblemTicketAlreadyLinked = "problems.ticket_already_linked";
    public const string ProblemChangeLinkExists = "problems.change_link_exists";
    public const string ProblemArticleNotAllowed = "problems.article_not_allowed";
    public const string ProblemBulkNotResolved = "problems.bulk_not_resolved";
    public const string ProblemKnownErrorIncomplete = "problems.known_error_incomplete";
    public const string ProblemResolutionRequired = "problems.resolution_required";
    public const string ProblemCancelReasonRequired = "problems.cancel_reason_required";
    public const string ProblemTransferSameTeam = "problems.transfer_same_team";

    public const string OutageEnded = "outages.ended";
    public const string OutageAlreadyActive = "outages.already_active";
    public const string OutageTicketNotIncident = "outages.ticket_not_incident";
    public const string OutageTicketAlreadyLinked = "outages.ticket_already_linked";
    public const string OutageCoordinatorNotStaff = "outages.coordinator_not_staff";

    public const string SearchQueryInvalid = "search.query_invalid";

    public const string ApprovalNotApprover = "approvals.not_approver";
    public const string ApprovalNotPending = "approvals.not_pending";
    public const string ApprovalReasonRequired = "approvals.reason_required";
    public const string ApprovalApproverInvalid = "approvals.approver_invalid";

    public const string CommentInternalNotAllowed = "comments.internal_not_allowed";
    public const string AttachmentTooLarge = "attachments.too_large";
    public const string AttachmentTooMany = "attachments.too_many";
    public const string AttachmentTypeNotAllowed = "attachments.type_not_allowed";
    public const string AttachmentScanUnavailable = "attachments.scan_unavailable";

    public const string CategoryTooDeep = "categories.too_deep";
    public const string CategoryNameTaken = "categories.name_taken";
    public const string RequestTypeNameTaken = "request_types.name_taken";
    public const string ServiceOptionTitleTaken = "service_options.title_taken";

    public const string TeamNameTaken = "teams.name_taken";
    public const string TeamIsIntake = "teams.is_intake";
    public const string MembershipExists = "teams.membership_exists";
    public const string MemberInactive = "teams.member_inactive";
    public const string MemberRoleInvalid = "teams.member_role_invalid";
    public const string EscalationContactInvalid = "teams.escalation_contact_invalid";

    public const string EmailTemplateUnknownVariable = "email_templates.unknown_variable";
    public const string EmailTemplateVariableNotAllowed = "email_templates.variable_not_allowed";
    public const string EmailDeliveryNotFailed = "email_deliveries.not_failed";
    public const string EmailDeliveryRecipientUnavailable = "email_deliveries.recipient_unavailable";

    public const string SlaCalendarEmpty = "sla.calendar_empty";
    public const string SlaInvalidTimeZone = "sla.invalid_time_zone";
    public const string SlaInvalidHours = "sla.invalid_hours";
    public const string SlaHolidayExists = "sla.holiday_exists";
    public const string SlaTargetMissing = "sla.target_missing";

    public const string KnowledgeInvalidTransition = "knowledge.invalid_transition";
    public const string KnowledgeInternalArticleInPublicReply = "knowledge.internal_article_in_public_reply";
    public const string KnowledgeArticleAlreadyLinked = "knowledge.article_already_linked";

    public const string ReportsUnknownReport = "reports.unknown_report";
    public const string ReportsUnknownMetric = "reports.unknown_metric";
    public const string ReportsInvalidFilter = "reports.invalid_filter";
    public const string ReportsExportTooLarge = "reports.export_too_large";
    public const string ReportsExportNotReady = "reports.export_not_ready";
    public const string ReportsExportExpired = "reports.export_expired";
    public const string ReportsExportAttemptsExhausted = "reports.export_attempts_exhausted";
    public const string ReportsExportQueueFull = "reports.export_queue_full";

    public const string ServiceNameTaken = "services.name_taken";
    public const string ServiceOwnerTeamInactive = "services.owner_team_inactive";
    public const string ServiceInactive = "services.inactive";
    public const string ServiceAssetNotLinkable = "services.asset_not_linkable";
    public const string ServiceAssetLinkExists = "services.asset_link_exists";

    public const string RatingNotRequester = "ratings.not_requester";
    public const string RatingNotRateable = "ratings.not_rateable";
    public const string RatingWindowClosed = "ratings.window_closed";
}
