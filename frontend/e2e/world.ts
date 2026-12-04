import { readdir, readFile } from 'node:fs/promises';
import { join } from 'node:path';

import { expect, type APIRequestContext, type Browser, type BrowserContext, type Page } from '@playwright/test';

import { changePassword, login, requiredEnv, messageAlert } from './helpers';

const ADMIN_NEW_PASSWORD = 'Admin-new-pass-2026';
const USER_PASSWORD = 'User-new-pass-2026';
const CSRF_PATH = '/api/v1/auth/csrf';
const CSRF_HEADER = 'X-CSRF-TOKEN';
/** Seeded users get a temporary password so the tests can sign in without reading email. */
const TEMPORARY_PASSWORD_DELIVERY = 'temporary_password';
const PROBLEM_WARNING_PERCENT = 50;
const HOME_HEADING = /^Merhaba/;

export interface Session {
  context: BrowserContext;
  page: Page;
}

/** Signs the first admin in; changes the temporary password when this is its first login in the database. */
export async function adminSession(browser: Browser): Promise<Session> {
  const context = await browser.newContext();
  const page = await context.newPage();
  const email = requiredEnv('E2E_ADMIN_EMAIL');
  await login(page, email, ADMIN_NEW_PASSWORD);
  const alert = messageAlert(page);
  // Wait for the login outcome: the alert (first run, new password not set yet) or the home heading.
  await expect(alert.or(page.getByRole('heading', { name: HOME_HEADING }))).toBeVisible();
  if (await alert.isVisible()) {
    const temporary = requiredEnv('E2E_ADMIN_TEMP_PASSWORD');
    await login(page, email, temporary);
    await expect(page).toHaveURL(/\/change-password$/);
    await changePassword(page, temporary, ADMIN_NEW_PASSWORD);
  }
  await expect(page.getByRole('heading', { name: HOME_HEADING })).toBeVisible();
  return { context, page };
}

/** Signs a user in with the temporary password and sets their own. */
export async function userSession(browser: Browser, email: string, temporaryPassword: string): Promise<Session> {
  const context = await browser.newContext();
  const page = await context.newPage();
  await login(page, email, temporaryPassword);
  await changePassword(page, temporaryPassword, USER_PASSWORD);
  await expect(page.getByRole('heading', { name: HOME_HEADING })).toBeVisible();
  return { context, page };
}

async function send(request: APIRequestContext, method: 'POST' | 'PUT', path: string, data: unknown): Promise<Record<string, unknown>> {
  const csrf = (await (await request.get(CSRF_PATH)).json()) as { token: string };
  const response = await request.fetch(path, { method, data, headers: { [CSRF_HEADER]: csrf.token } });
  expect(response.ok(), `${method} ${path} → ${response.status()} ${response.ok() ? '' : await response.text()}`).toBe(true);
  return (await response.json()) as Record<string, unknown>;
}

export interface World {
  employeeEmail: string;
  employeePassword: string;
  itEmail: string;
  itPassword: string;
  /** The IT member's user id and the intake team's id and name: the owner team of a change. */
  itUserId: string;
  teamId: string;
  teamName: string;
  requestTypeName: string;
  assetTag: string;
  /** Id of the in-stock device, for its QR scan link. */
  assetId: string;
  /** Brand and model as the UI shows them (the brand carries the run suffix). */
  assetName: string;
  /** Unique per seed, so a report filtered by it counts only this world's tickets. */
  departmentName: string;
}

/**
 * Seeds one organisation through the admin API: location, department approved by the admin, intake team with an
 * IT member, a request type that needs approval, an employee and a device in stock.
 */
export async function seedWorld(admin: Session): Promise<World> {
  const request = admin.context.request;
  const suffix = Date.now().toString();
  const me = (await (await request.get('/api/v1/auth/me')).json()) as { id: string };
  const location = await send(request, 'POST', '/api/v1/admin/locations', { name: `Merkez ${suffix}`, parentId: null });
  const department = await send(request, 'POST', '/api/v1/admin/departments', { name: `Muhasebe ${suffix}`, approverUserId: me.id });
  const employeeEmail = `calisan-${suffix}@example.com`;
  const itEmail = `it-${suffix}@example.com`;
  const employee = await send(request, 'POST', '/api/v1/admin/users', {
    firstName: 'Ayşe', lastName: 'Kaya', email: employeeEmail, role: 'employee', departmentId: department.id, locationId: location.id,
    delivery: TEMPORARY_PASSWORD_DELIVERY,
  });
  const it = await send(request, 'POST', '/api/v1/admin/users', {
    firstName: 'Can', lastName: 'Demir', email: itEmail, role: 'it_staff', departmentId: null, locationId: null, delivery: TEMPORARY_PASSWORD_DELIVERY,
  });
  const team = await send(request, 'POST', '/api/v1/admin/teams', { name: `Servis Masası ${suffix}` });
  await send(request, 'POST', `/api/v1/admin/teams/${String(team.id)}/members`, { userId: it.userId });
  await send(request, 'PUT', `/api/v1/admin/teams/${String(team.id)}`, { version: team.version, name: team.name, isDefaultIntake: true });
  const requestTypeName = `Yeni dizüstü ${suffix}`;
  await send(request, 'POST', '/api/v1/admin/request-types', { name: requestTypeName, requiresApproval: true });
  // Brand and model come from the admin catalog (ADR-0023); names carry the run suffix so runs never collide.
  const brand = await send(request, 'POST', '/api/v1/admin/brands', { name: `Lenovo ${suffix}` });
  const model = await send(request, 'POST', '/api/v1/admin/models', { brandId: brand.id, type: 'laptop', name: 'T14' });
  // The server assigns the asset tag (ADR-0023).
  const asset = await send(request, 'POST', '/api/v1/assets', { modelId: model.id, locationId: location.id });
  const assetTag = String(asset.assetTag);
  const assetId = String(asset.id);
  const assetName = `${String(brand.name)} T14`;
  return {
    employeeEmail,
    employeePassword: String(employee.temporaryPassword),
    itEmail,
    itPassword: String(it.temporaryPassword),
    itUserId: String(it.userId),
    teamId: String(team.id),
    teamName: String(team.name),
    requestTypeName,
    assetTag,
    assetId,
    assetName,
    departmentName: String(department.name),
  };
}

export interface SecondTeam {
  teamId: string;
  teamName: string;
  email: string;
  password: string;
}

/** A second IT team with one member, for work handed between teams (ADR-0031). */
export async function seedSecondTeam(admin: Session): Promise<SecondTeam> {
  const request = admin.context.request;
  const suffix = Date.now().toString();
  const email = `db-${suffix}@example.com`;
  const member = await send(request, 'POST', '/api/v1/admin/users', {
    firstName: 'Deniz', lastName: 'Yıldız', email, role: 'it_staff', departmentId: null, locationId: null, delivery: TEMPORARY_PASSWORD_DELIVERY,
  });
  const teamName = `Veritabanı ${suffix}`;
  const team = await send(request, 'POST', '/api/v1/admin/teams', { name: teamName });
  await send(request, 'POST', `/api/v1/admin/teams/${String(team.id)}/members`, { userId: member.userId });
  return { teamId: String(team.id), teamName, email, password: String(member.temporaryPassword) };
}

export interface SecondAdmin {
  email: string;
  password: string;
}

/** A second active admin: the one who may approve a change the first admin's team plans (ADR-0031). */
export async function seedSecondAdmin(admin: Session): Promise<SecondAdmin> {
  const suffix = Date.now().toString();
  const email = `admin2-${suffix}@example.com`;
  const created = await send(admin.context.request, 'POST', '/api/v1/admin/users', {
    firstName: 'Selin', lastName: 'Arslan', email, role: 'admin', departmentId: null, locationId: null, delivery: TEMPORARY_PASSWORD_DELIVERY,
  });
  return { email, password: String(created.temporaryPassword) };
}

const CHANGE_WINDOW_START = '2030-03-01T22:00:00Z';
const CHANGE_WINDOW_END = '2030-03-02T01:00:00Z';
const DEFAULT_AFFECTED_SERVICE = 'Dosya sunucusu';

export interface ChangeOptions {
  windowStart?: string;
  windowEnd?: string;
  /** A unique service keeps changes of other specs from conflicting with this one by service name. */
  affectedService?: string;
}

/** Creates a draft change with full plans through the API as the session's user, owned by the world's team. */
export async function seedChange(author: Session, world: World, title: string, assetId: string | null, options: ChangeOptions = {}): Promise<string> {
  const created = await send(author.context.request, 'POST', '/api/v1/changes', {
    draft: {
      title, justification: 'Planlı bakım', affectedService: options.affectedService ?? DEFAULT_AFFECTED_SERVICE, risk: 'medium', impact: 'low',
      windowStart: options.windowStart ?? CHANGE_WINDOW_START, windowEnd: options.windowEnd ?? CHANGE_WINDOW_END,
      implementationPlan: 'Sunucuyu güncelle', verificationPlan: 'Paylaşımlara eriş', backoutPlan: 'Eski sürüme dön',
    },
    ownerTeamId: world.teamId,
    ownerId: world.itUserId,
    assetIds: assetId === null ? [] : [assetId],
  });
  return String(created.number);
}

/** Opens a task of a change phase through the API as the session's user. */
export async function seedChangeTask(author: Session, changeNumber: string, phase: string, title: string, teamId: string): Promise<string> {
  const created = await send(author.context.request, 'POST', '/api/v1/tasks', {
    title, description: null, teamId, assigneeId: null, priority: 'p3', dueDate: null, ticketNumber: null, changeNumber, phase,
  });
  return String(created.number);
}

/** Submits a draft change for approval as the session's user. */
export async function submitChange(author: Session, changeNumber: string): Promise<void> {
  const detail = (await (await author.context.request.get(`/api/v1/changes/${changeNumber}`)).json()) as { detail: { version: number } };
  await send(author.context.request, 'POST', `/api/v1/changes/${changeNumber}/submit`, { version: detail.detail.version });
}

async function versionOf(request: APIRequestContext, path: string, pick: (body: Record<string, unknown>) => unknown): Promise<number> {
  return Number(pick((await (await request.get(path)).json()) as Record<string, unknown>));
}

/**
 * Takes a scheduled change with one open Uygulama task through implementation and closes it as Başarılı, as the
 * session's user (a member of the owner team). The task is claimed, started and completed on the way.
 */
export async function closeChangeSuccessfully(owner: Session, changeNumber: string, taskNumber: string): Promise<void> {
  const request = owner.context.request;
  const changeVersion = () => versionOf(request, `/api/v1/changes/${changeNumber}`, (body) => (body.detail as { version: number }).version);
  const taskVersion = () => versionOf(request, `/api/v1/tasks/${taskNumber}`, (body) => body.version);
  await send(request, 'POST', `/api/v1/changes/${changeNumber}/start-implementation`, { version: await changeVersion() });
  await send(request, 'POST', `/api/v1/tasks/${taskNumber}/claim`, { version: await taskVersion() });
  await send(request, 'POST', `/api/v1/tasks/${taskNumber}/start`, { version: await taskVersion() });
  await send(request, 'POST', `/api/v1/tasks/${taskNumber}/complete`, { version: await taskVersion(), resultNote: 'Tamamlandı' });
  await send(request, 'POST', `/api/v1/changes/${changeNumber}/finish-implementation`, { version: await changeVersion() });
  await send(request, 'POST', `/api/v1/changes/${changeNumber}/close`, {
    version: await changeVersion(), outcome: 'successful', verificationNote: 'Doğrulandı', backoutNote: null, closingNote: null, actualEnd: null, result: 'as_planned',
  });
}

export type ArticleVisibility = 'employees' | 'internal';

export interface SeededArticle {
  id: string;
  title: string;
}

/** Creates and publishes an article as the session's user (IT staff or admin). */
/** A new brand with one model of the type; returns the brand name (unique per call). */
export async function seedBrandWithModel(admin: Session, brandPrefix: string, type: string, modelName: string): Promise<string> {
  const request = admin.context.request;
  const name = `${brandPrefix} ${Date.now().toString()}`;
  const brand = await send(request, 'POST', '/api/v1/admin/brands', { name });
  await send(request, 'POST', '/api/v1/admin/models', { brandId: brand.id, type, name: modelName });
  return name;
}

export async function seedPublishedArticle(author: Session, title: string, visibility: ArticleVisibility): Promise<SeededArticle> {
  const request = author.context.request;
  const created = await send(request, 'POST', '/api/v1/kb/articles', { title, summary: `${title} özeti`, body: `${title} adımları`, categoryId: null, visibility });
  await send(request, 'POST', `/api/v1/kb/articles/${String(created.id)}/publish`, { version: created.version });
  return { id: String(created.id), title };
}

/** Opens incidents as the session's user (the requester) and returns their numbers, oldest first. */
export async function seedIncidents(requester: Session, subjects: readonly string[]): Promise<string[]> {
  const numbers: string[] = [];
  for (const subject of subjects) {
    const ticket = await send(requester.context.request, 'POST', '/api/v1/tickets/incidents', { subject, description: subject, categoryId: null, locationId: null });
    numbers.push(String(ticket.number));
  }
  return numbers;
}

/** Creates a service owned by the team through the admin API, links the asset to it and returns the service id. */
export async function seedService(admin: Session, name: string, ownerTeamId: string, assetId: string): Promise<string> {
  const request = admin.context.request;
  const service = await send(request, 'POST', '/api/v1/admin/services', { name, description: `${name} hizmeti`, ownerTeamId });
  const id = String(service.id);
  await send(request, 'POST', `/api/v1/admin/services/${id}/assets`, { assetId });
  return id;
}

/** Hands a ticket to another team as the session's user (a member of the team that holds it). */
export async function transferTicket(staff: Session, ticketNumber: string, teamId: string): Promise<void> {
  const body = (await (await staff.context.request.get(`/api/v1/tickets/${ticketNumber}`)).json()) as { version?: number; detail?: { version: number } };
  const version = body.version ?? body.detail?.version ?? 0;
  await send(staff.context.request, 'POST', `/api/v1/tickets/${ticketNumber}/transfer`, {
    version, teamId, assigneeId: null, reason: 'other_team_responsibility', note: null,
  });
}

/** Sets the known-error target (and a 50 % warning) of one impact level through the admin API, keeping the other levels. */
export async function setProblemTarget(admin: Session, impact: 'low' | 'medium' | 'high', targetMinutes: number): Promise<void> {
  const request = admin.context.request;
  const current = (await (await request.get('/api/v1/admin/sla/problem-targets')).json()) as {
    version: number;
    targets: { impact: string; targetMinutes: number; warningPercent: number }[];
  };
  const targets = current.targets.filter((x) => x.impact !== impact);
  targets.push({ impact, targetMinutes, warningPercent: PROBLEM_WARNING_PERCENT });
  await send(request, 'PUT', '/api/v1/admin/sla/problem-targets', { targets, version: current.version });
}

const ALL_WEEKDAYS = ['monday', 'tuesday', 'wednesday', 'thursday', 'friday', 'saturday', 'sunday'] as const;
const ROUND_THE_CLOCK_START = '00:00:00';
const ROUND_THE_CLOCK_END = '23:59:00';
const FAST_TARGET_MINUTES = 2;
const FAST_WARNING_PERCENT = 50;

/**
 * Makes new tickets reach the SLA warning within about two minutes at any hour: the calendar runs round the clock and every
 * ticket target is two minutes with a 50 % warning. The monitor job still decides when the warning is set (about one minute).
 * The policy and the calendar are global, so the caller must run the returned function to put them back.
 */
export async function makeTicketSlaWarnFast(admin: Session): Promise<() => Promise<void>> {
  const request = admin.context.request;
  const calendar = (await (await request.get('/api/v1/admin/sla/calendar')).json()) as { version: number; timeZone: string; hours: unknown[] };
  const policy = (await (await request.get('/api/v1/admin/sla/policy')).json()) as { targets: Record<string, unknown>[]; pauseRules: unknown[] };
  await send(request, 'PUT', '/api/v1/admin/sla/calendar', {
    version: calendar.version,
    timeZone: calendar.timeZone,
    hours: ALL_WEEKDAYS.map((weekday) => ({ weekday, startsAt: ROUND_THE_CLOCK_START, endsAt: ROUND_THE_CLOCK_END })),
  });
  await send(request, 'POST', '/api/v1/admin/sla/policy', {
    targets: policy.targets.map((target) => ({ ...target, targetMinutes: FAST_TARGET_MINUTES, warningPercent: FAST_WARNING_PERCENT })),
    pauseRules: policy.pauseRules,
  });
  return async () => {
    const current = (await (await request.get('/api/v1/admin/sla/calendar')).json()) as { version: number };
    await send(request, 'PUT', '/api/v1/admin/sla/calendar', { version: current.version, timeZone: calendar.timeZone, hours: calendar.hours });
    await send(request, 'POST', '/api/v1/admin/sla/policy', { targets: policy.targets, pauseRules: policy.pauseRules });
  };
}

/** Opens a problem as the session's user and returns its number. */
export async function seedProblem(author: Session, title: string, impact: 'low' | 'medium' | 'high', ownerTeamId: string): Promise<string> {
  const problem = await send(author.context.request, 'POST', '/api/v1/problems', {
    title, description: title, impact, ownerTeamId, ownerId: null, incidentNumber: null,
  });
  return String(problem.number);
}

/** Queues a background export of a report figure's rows as the session's user; the query matches the drill-down URL. */
export async function requestBackgroundExport(session: Session, query: URLSearchParams): Promise<void> {
  await send(session.context.request, 'POST', `/api/v1/reports/exports?${query.toString()}`, undefined);
}

const PICKUP_ENV = 'E2E_EMAIL_PICKUP_FOLDER';
const EMAIL_TIMEOUT_MS = 30_000;
const EMAIL_POLL_MS = 500;
const EML_EXTENSION = '.eml';
const HEADER_BODY_SEPARATOR = /\r?\n\r?\n/;
const HEADER_FOLD = /\r?\n[ \t]+/g;

export interface PickedUpEmail {
  from: string;
  to: string;
  subject: string;
  body: string;
}

function decodeQuotedPrintable(text: string): string {
  const unfolded = text.replace(/=\r?\n/g, '');
  const bytes: number[] = [];
  for (let index = 0; index < unfolded.length; index++) {
    const hex = unfolded.slice(index + 1, index + 3);
    if (unfolded[index] === '=' && /^[0-9A-Fa-f]{2}$/.test(hex)) {
      bytes.push(Number.parseInt(hex, 16));
      index += 2;
    } else {
      bytes.push(...Buffer.from(unfolded[index] ?? ''));
    }
  }
  return Buffer.from(bytes).toString('utf8');
}

function decodeEncodedWords(value: string): string {
  return value.replace(/=\?utf-8\?([bq])\?([^?]*)\?=/gi, (_match, encoding: string, payload: string) =>
    encoding.toLowerCase() === 'b' ? Buffer.from(payload, 'base64').toString('utf8') : decodeQuotedPrintable(payload.replace(/_/g, ' ')),
  );
}

/** Parses the plain-text single-part message the Pickup sender writes (UTF-8, quoted-printable or base64 body). */
function parseEml(raw: string): PickedUpEmail {
  const [head = '', ...rest] = raw.split(HEADER_BODY_SEPARATOR);
  const headers = head.replace(HEADER_FOLD, ' ');
  const header = (name: string) => new RegExp(`^${name}:\\s*(.*)$`, 'im').exec(headers)?.[1] ?? '';
  const encoding = header('Content-Transfer-Encoding').trim().toLowerCase();
  const rawBody = rest.join('\n\n');
  const body =
    encoding === 'base64' ? Buffer.from(rawBody.replace(/\s+/g, ''), 'base64').toString('utf8')
    : encoding === 'quoted-printable' ? decodeQuotedPrintable(rawBody)
    : rawBody;
  const address = (name: string) => (/<([^>]+)>/.exec(header(name))?.[1] ?? header(name).trim()).toLowerCase();
  return { from: address('From'), to: address('To'), subject: decodeEncodedWords(header('Subject')), body };
}

/** Polls the Pickup folder (set by tools/e2e.sh) until a message to `to` whose body contains `bodyText` arrives. */
export async function waitForEmail(to: string, bodyText: string): Promise<PickedUpEmail> {
  const folder = requiredEnv(PICKUP_ENV);
  const deadline = Date.now() + EMAIL_TIMEOUT_MS;
  for (;;) {
    const names = (await readdir(folder).catch(() => [] as string[])).filter((name) => name.endsWith(EML_EXTENSION));
    for (const name of names) {
      const email = parseEml(await readFile(join(folder, name), 'utf8'));
      if (email.to === to.toLowerCase() && email.body.includes(bodyText)) {
        return email;
      }
    }
    if (Date.now() > deadline) {
      throw new Error(`No email to ${to} containing "${bodyText}" in ${folder} within ${EMAIL_TIMEOUT_MS} ms.`);
    }
    await new Promise((resolve) => setTimeout(resolve, EMAIL_POLL_MS));
  }
}
