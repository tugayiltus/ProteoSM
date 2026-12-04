import { performance } from 'node:perf_hooks';

import { request, type APIRequestContext, type APIResponse } from '@playwright/test';

/**
 * Pilot capacity run for docs/release/capacity.md, started by tools/load-pilot.sh against a seeded stack.
 * Virtual users sign in as the seeded employees and IT staff and repeat a realistic mix with think time.
 * Each load level runs for LOAD_LEVEL_SECONDS; an admin starts one synchronous Excel export in the middle of each level.
 * After the levels, LOAD_BURST employees create an incident at the same moment.
 * Output lines: LEVEL (per level and operation), EXPORT, BURST (ticket numbers), MARK (level start and end, epoch ms).
 */

const CSRF_PATH = '/api/v1/auth/csrf';
const LOGIN_PATH = '/api/v1/auth/login';
const CSRF_HEADER = 'X-CSRF-TOKEN';
/** The API marks its antiforgery cookie Secure; this header makes it treat the plain-HTTP local call as HTTPS. */
const FORWARDED_PROTO_HEADER = 'X-Forwarded-Proto';
const FORWARDED_PROTO = 'https';
const PILOT_DOMAIN = 'pilot.example.com';
const EMPLOYEE_PREFIX = 'personel';
const IT_PREFIX = 'it';
const ADMIN_LOCAL_PART = 'admin';
/** Seeded account counts (backend `PilotSeed.Employees`, `PilotSeed.ItStaff`). */
const SEEDED_EMPLOYEES = 50;
const SEEDED_IT_STAFF = 8;
/** Share of virtual users that act as IT staff; the rest act as employees. */
const IT_SHARE = 0.15;
const ACCOUNT_DIGITS = 2;
const MS_PER_SECOND = 1000;
const MIN_THINK_MS = 1000;
const MAX_THINK_MS = 4000;
/** Password hashing is slow on purpose, so sign-ins run a few at a time. */
const SIGN_IN_CONCURRENCY = 10;
const PERCENTILE_95 = 0.95;
const MEDIAN = 0.5;
const HTTP_CLIENT_ERROR = 400;
const HTTP_SERVER_ERROR = 500;
const EMPLOYEE_PAGE_SIZE = 20;
const IT_PAGE_SIZE = 50;
const KB_TERMS = ['yazıcı', 'parola', 'vpn', 'e-posta'] as const;
const SEARCH_TERMS = ['yazıcı', 'ekran', 'bağlantı', 'şifre'] as const;
const DRILLDOWN_REPORT = 'incidents';
const PUBLIC_VISIBILITY = 'public';
const INTERNAL_VISIBILITY = 'internal';

type Role = 'employee' | 'it';
interface Operation {
  name: string;
  weight: number;
  run: (user: VirtualUser) => Promise<APIResponse | null>;
}
interface VirtualUser {
  role: Role;
  context: APIRequestContext;
  csrf: string;
  tickets: string[];
}
interface Sample {
  operation: string;
  ms: number;
  status: number;
}

function env(name: string, fallback?: string): string {
  const value = process.env[name] ?? fallback;
  if (!value) {
    throw new Error(`${name} is not set; run this through tools/load-pilot.sh.`);
  }
  return value;
}

const pick = <T>(items: readonly T[]): T => items[Math.floor(Math.random() * items.length)] as T;
const sleep = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));
const thinkTime = () => MIN_THINK_MS + Math.random() * (MAX_THINK_MS - MIN_THINK_MS);
const account = (prefix: string, index: number) => `${prefix}${String(index + 1).padStart(ACCOUNT_DIGITS, '0')}@${PILOT_DOMAIN}`;

function quantile(sorted: number[], fraction: number): number {
  const index = Math.min(sorted.length - 1, Math.ceil(sorted.length * fraction) - 1);
  return sorted[Math.max(0, index)] ?? 0;
}

async function signIn(baseURL: string, email: string, password: string): Promise<{ context: APIRequestContext; csrf: string }> {
  const context = await request.newContext({ baseURL, extraHTTPHeaders: { [FORWARDED_PROTO_HEADER]: FORWARDED_PROTO } });
  const before = (await (await context.get(CSRF_PATH)).json()) as { token: string };
  const response = await context.post(LOGIN_PATH, { data: { email, password }, headers: { [CSRF_HEADER]: before.token } });
  if (!response.ok()) {
    throw new Error(`Sign-in of ${email} failed: ${response.status()}`);
  }
  // The token is bound to the signed-in user, so it is read again after the sign-in.
  const after = (await (await context.get(CSRF_PATH)).json()) as { token: string };
  return { context, csrf: after.token };
}

/** Keeps the numbers of tickets the user can see, so detail and comment calls hit real tickets. */
async function rememberTickets(user: VirtualUser, response: APIResponse) {
  if (response.ok()) {
    const page = (await response.json()) as { items: { number: string }[] };
    if (page.items.length > 0) {
      user.tickets = page.items.map((item) => item.number);
    }
  }
}

function comment(user: VirtualUser, visibility: string) {
  if (user.tickets.length === 0) {
    return Promise.resolve(null);
  }
  return user.context.post(`/api/v1/tickets/${pick(user.tickets)}/comments`, {
    multipart: { body: 'Yük testi yorumu', visibility },
    headers: { [CSRF_HEADER]: user.csrf },
  });
}

function createIncident(user: VirtualUser, tag: string) {
  return user.context.post('/api/v1/tickets/incidents', {
    data: { subject: `${tag} yük testi arızası`, description: 'Yük testi için açıldı.', categoryId: null, locationId: null },
    headers: { [CSRF_HEADER]: user.csrf },
  });
}

function operations(tag: string): Record<Role, Operation[]> {
  return {
    employee: [
      {
        name: 'Employee: my tickets',
        weight: 35,
        run: async (user) => {
          const response = await user.context.get(`/api/v1/tickets?pageSize=${EMPLOYEE_PAGE_SIZE}`);
          await rememberTickets(user, response);
          return response;
        },
      },
      { name: 'Employee: ticket detail', weight: 20, run: (user) => (user.tickets.length > 0 ? user.context.get(`/api/v1/tickets/${pick(user.tickets)}`) : Promise.resolve(null)) },
      { name: 'Employee: knowledge search', weight: 15, run: (user) => user.context.get(`/api/v1/kb/articles?search=${encodeURIComponent(pick(KB_TERMS))}`) },
      { name: 'Employee: create incident', weight: 10, run: (user) => createIncident(user, tag) },
      { name: 'Employee: public comment', weight: 20, run: (user) => comment(user, PUBLIC_VISIBILITY) },
    ],
    it: [
      {
        name: 'IT: workspace queue',
        weight: 30,
        run: async (user) => {
          const response = await user.context.get(`/api/v1/tickets?queue=unassigned&pageSize=${IT_PAGE_SIZE}`);
          await rememberTickets(user, response);
          return response;
        },
      },
      { name: 'IT: ticket list', weight: 25, run: (user) => user.context.get(`/api/v1/tickets?pageSize=${IT_PAGE_SIZE}`) },
      { name: 'IT: central search', weight: 20, run: (user) => user.context.get(`/api/v1/search?q=${encodeURIComponent(pick(SEARCH_TERMS))}`) },
      { name: 'IT: ticket detail', weight: 15, run: (user) => (user.tickets.length > 0 ? user.context.get(`/api/v1/tickets/${pick(user.tickets)}`) : Promise.resolve(null)) },
      { name: 'IT: internal comment', weight: 10, run: (user) => comment(user, INTERNAL_VISIBILITY) },
    ],
  };
}

function choose(list: Operation[]): Operation {
  const total = list.reduce((sum, operation) => sum + operation.weight, 0);
  let roll = Math.random() * total;
  for (const operation of list) {
    roll -= operation.weight;
    if (roll < 0) {
      return operation;
    }
  }
  return list[list.length - 1] as Operation;
}

async function signInAll(baseURL: string, password: string, count: number): Promise<VirtualUser[]> {
  const users: VirtualUser[] = [];
  const itCount = Math.round(count * IT_SHARE);
  const plan = Array.from({ length: count }, (_, index): { role: Role; email: string } =>
    index < itCount ? { role: 'it', email: account(IT_PREFIX, index % SEEDED_IT_STAFF) } : { role: 'employee', email: account(EMPLOYEE_PREFIX, (index - itCount) % SEEDED_EMPLOYEES) },
  );
  for (let start = 0; start < plan.length; start += SIGN_IN_CONCURRENCY) {
    const batch = plan.slice(start, start + SIGN_IN_CONCURRENCY);
    users.push(...(await Promise.all(batch.map(async ({ role, email }) => ({ role, ...(await signIn(baseURL, email, password)), tickets: [] })))));
  }
  return users;
}

async function runLevel(users: VirtualUser[], mix: Record<Role, Operation[]>, seconds: number, records: Sample[]) {
  const endAt = performance.now() + seconds * MS_PER_SECOND;
  await Promise.all(
    users.map(async (user) => {
      // Users start spread over one think time, so the level does not open with one burst.
      await sleep(Math.random() * MAX_THINK_MS);
      while (performance.now() < endAt) {
        const operation = choose(mix[user.role]);
        const started = performance.now();
        const response = await operation.run(user);
        if (response !== null) {
          await response.body();
          records.push({ operation: operation.name, ms: performance.now() - started, status: response.status() });
        }
        await sleep(thinkTime());
      }
    }),
  );
}

async function timedExport(admin: VirtualUser): Promise<{ ms: number; status: number }> {
  const report = (await (await admin.context.get(`/api/v1/reports/${DRILLDOWN_REPORT}`)).json()) as { figures: { metric: string; numerator: number | null }[] };
  const metric = report.figures.find((figure) => figure.numerator !== null)?.metric ?? '';
  const started = performance.now();
  const response = await admin.context.get(`/api/v1/reports/${DRILLDOWN_REPORT}/export?metric=${encodeURIComponent(metric)}`);
  await response.body();
  return { ms: performance.now() - started, status: response.status() };
}

function printLevel(level: string, users: number, seconds: number, records: Sample[]) {
  const byOperation = new Map<string, Sample[]>();
  for (const record of records) {
    byOperation.set(record.operation, [...(byOperation.get(record.operation) ?? []), record]);
  }
  const serverErrors = records.filter((record) => record.status >= HTTP_SERVER_ERROR).length;
  const clientErrors = records.filter((record) => record.status >= HTTP_CLIENT_ERROR && record.status < HTTP_SERVER_ERROR).length;
  console.log(`TOTAL ${level}|${users}|${records.length}|${(records.length / seconds).toFixed(1)}|${serverErrors}|${clientErrors}`);
  for (const [operation, list] of [...byOperation.entries()].sort(([a], [b]) => a.localeCompare(b))) {
    const sorted = list.map((record) => record.ms).sort((a, b) => a - b);
    const failed = list.filter((record) => record.status >= HTTP_CLIENT_ERROR);
    const statuses = [...new Set(failed.map((record) => record.status))].join('/');
    console.log(`LEVEL ${level}|${operation}|${list.length}|${quantile(sorted, MEDIAN).toFixed(0)}|${quantile(sorted, PERCENTILE_95).toFixed(0)}|${failed.length}${statuses ? ` (${statuses})` : ''}`);
  }
}

async function main() {
  const baseURL = env('LOAD_BASE_URL');
  const password = env('LOAD_PASSWORD');
  const pilotUsers = Number(env('LOAD_PILOT_USERS'));
  const levels = env('LOAD_LEVELS').split(',').map(Number);
  const seconds = Number(env('LOAD_LEVEL_SECONDS'));
  const burst = Number(env('LOAD_BURST'));
  const tag = env('LOAD_TAG');

  const admin = { role: 'it' as const, ...(await signIn(baseURL, `${ADMIN_LOCAL_PART}@${PILOT_DOMAIN}`, password)), tickets: [] };
  const mix = operations(tag);
  for (const factor of levels) {
    const count = pilotUsers * factor;
    const users = await signInAll(baseURL, password, count);
    const records: Sample[] = [];
    const level = `${factor}x`;
    console.log(`MARK ${level} start ${Date.now()}`);
    const exportRun = sleep((seconds * MS_PER_SECOND) / 2).then(() => timedExport(admin));
    await runLevel(users, mix, seconds, records);
    const exported = await exportRun;
    console.log(`MARK ${level} end ${Date.now()}`);
    console.log(`EXPORT ${level}|${exported.ms.toFixed(0)}|${exported.status}`);
    printLevel(level, count, seconds, records);
    await Promise.all(users.map((user) => user.context.dispose()));
  }

  const burstUsers = (await signInAll(baseURL, password, Math.round(burst / (1 - IT_SHARE)))).filter((user) => user.role === 'employee').slice(0, burst);
  const created = await Promise.all(burstUsers.map((user) => createIncident(user, `${tag}-burst`)));
  const numbers: string[] = [];
  let failed = 0;
  for (const response of created) {
    if (response.ok()) {
      numbers.push(((await response.json()) as { number: string }).number);
    } else {
      failed++;
    }
  }
  console.log(`BURST ${burstUsers.length}|${failed}|${numbers.join(',')}`);
  await Promise.all([...burstUsers.map((user) => user.context.dispose()), admin.context.dispose()]);
}

main().catch((error: unknown) => {
  console.error(error instanceof Error ? error.message : error);
  process.exit(1);
});
