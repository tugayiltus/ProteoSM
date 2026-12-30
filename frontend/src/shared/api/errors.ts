export const ERROR_CODES = {
  unexpected: 'common.unexpected',
  required: 'validation.required',
  tooLong: 'validation.too_long',
  invalidEmail: 'validation.invalid_email',
  passwordPolicy: 'auth.password_policy',
  unauthenticated: 'auth.unauthenticated',
  invalidCredentials: 'auth.invalid_credentials',
  tokenInvalid: 'auth.token_invalid',
  passwordChangeRequired: 'auth.password_change_required',
  csrfInvalid: 'auth.csrf_invalid',
  concurrencyConflict: 'concurrency.conflict',
  referenceInactive: 'common.reference_inactive',
  emailTaken: 'users.email_taken',
  authProviderNameTaken: 'auth_providers.name_taken',
  departmentNameTaken: 'departments.name_taken',
  approverInvalid: 'departments.approver_invalid',
  locationNameTaken: 'locations.name_taken',
  locationCycle: 'locations.cycle',
  teamNameTaken: 'teams.name_taken',
  assetTagTaken: 'assets.tag_taken',
  assetSerialTaken: 'assets.serial_taken',
  assetModelInactive: 'assets.model_inactive',
  assetCatalogDuplicate: 'assets.catalog_duplicate',
  categoryNameTaken: 'categories.name_taken',
  categoryTooDeep: 'categories.too_deep',
  requestTypeNameTaken: 'request_types.name_taken',
  serviceOptionTitleTaken: 'service_options.title_taken',
  serviceOptionInactive: 'tickets.service_option_inactive',
  announcementInvalidPeriod: 'announcements.invalid_period',
  changeTemplateNameTaken: 'change_templates.name_taken',
  valueInvalid: 'validation.invalid',
  monitoringNameTaken: 'monitoring.name_taken',
  monitoringRequesterInvalid: 'monitoring.requester_invalid',
  releaseOwnerTeamNotAllowed: 'releases.owner_team_not_allowed',
  releaseOwnerNotInTeam: 'releases.owner_not_in_team',
  softwareNameTaken: 'licences.software_name_taken',
  softwareInactive: 'licences.software_inactive',
  licenceOwnerTeamInactive: 'licences.owner_team_inactive',
  licenceQuantityBelowUse: 'licences.quantity_below_use',
  serviceNameTaken: 'services.name_taken',
  serviceOwnerTeamInactive: 'services.owner_team_inactive',
  reportExportTooLarge: 'reports.export_too_large',
  emailSettingsNotTested: 'email_settings.not_tested',
  emailSettingsPlainTextLogin: 'email_settings.plain_text_login',
} as const;

const NETWORK_STATUS = 0;
const HTTP_CLIENT_ERROR_MIN = 400;
const HTTP_SERVER_ERROR_MIN = 500;
const NETWORK_CODE = 'network';

export class ApiError extends Error {
  readonly status: number;
  readonly code: string;
  readonly fieldErrors: Readonly<Record<string, string[]>>;
  /** The redacted mail server message when a save of active mail settings failed its test send. */
  readonly testDetail: string | null;

  constructor(status: number, code: string, fieldErrors: Record<string, string[]> = {}, testDetail: string | null = null) {
    super(code);
    this.name = 'ApiError';
    this.status = status;
    this.code = code;
    this.fieldErrors = fieldErrors;
    this.testDetail = testDetail;
  }
}

/** The request never reached the server (offline, DNS, CORS). */
export class NetworkError extends ApiError {
  constructor(cause: unknown) {
    super(NETWORK_STATUS, NETWORK_CODE);
    this.name = 'NetworkError';
    this.cause = cause;
  }
}

interface ProblemBody {
  code?: unknown;
  errors?: unknown;
  testDetail?: unknown;
}

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null;

function readFieldErrors(value: unknown): Record<string, string[]> {
  if (!isRecord(value)) {
    return {};
  }
  return Object.fromEntries(
    Object.entries(value).map(([field, codes]) => [field, Array.isArray(codes) ? codes.filter((c): c is string => typeof c === 'string') : []]),
  );
}

export function toApiError(status: number, body: unknown): ApiError {
  const problem: ProblemBody = isRecord(body) ? body : {};
  const code = typeof problem.code === 'string' ? problem.code : ERROR_CODES.unexpected;
  const testDetail = typeof problem.testDetail === 'string' ? problem.testDetail : null;
  return new ApiError(status, code, readFieldErrors(problem.errors), testDetail);
}

/** True for a 4xx answer: the same request gives the same answer, so a retry does not help. */
export function isClientError(error: unknown): boolean {
  return error instanceof ApiError && error.status >= HTTP_CLIENT_ERROR_MIN && error.status < HTTP_SERVER_ERROR_MIN;
}

/** True when the server refused a write because the row changed after the client read it. */
export function isConcurrencyConflict(error: unknown): boolean {
  return error instanceof ApiError && error.code === ERROR_CODES.concurrencyConflict;
}
