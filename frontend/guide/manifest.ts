import type { Locator, Page } from '@playwright/test';

/**
 * Screenshots of the user guide (docs/user-guides/images/<id>-desktop.png), driven by guide/screenshots.ts against the
 * seeded pilot database (tools/seed-pilot.sh). Ids are grouped by the guide page that shows them. The guide shows the
 * desktop screen only.
 */

/** A signed-in seed role, or `guest` for the sign-in screens, which the run takes without signing in. */
export type GuideRole = 'guest' | 'employee' | 'it' | 'approver' | 'admin';

/** Seed accounts (backend Features/Pilot): the first account of each signed-in role. */
export const ROLE_EMAILS: Record<Exclude<GuideRole, 'guest'>, string> = {
  employee: 'personel01@pilot.example.com',
  it: 'it01@pilot.example.com',
  approver: 'onay01@pilot.example.com',
  admin: 'admin@pilot.example.com',
};

export const DESKTOP_VIEWPORT = { width: 1280, height: 800 };

/** File name suffix of every guide image. */
export const IMAGE_SUFFIX = '-desktop.png';

export interface GuideShot {
  /** File stem; the image is `<id>-desktop.png`. */
  id: string;
  role: GuideRole;
  path: string;
  /** Optional step run after the page loaded and before the picture is taken (open a dialog, switch a tab). */
  setup?: (page: Page) => Promise<void>;
}

/** Record links of a list table: the number, tag or name in each row opens the record. */
const recordLinks = (page: Page): Locator => page.getByRole('table').getByRole('link');

/** Accessible name of the knowledge base article list; its links open the articles. */
const ARTICLE_LIST = 'Makaleler';

/** Incident links in the "İlgili arızalar" panel of a problem; their name starts with the incident number. */
const INCIDENT_LINK = /^INC-/;

/** Clicks the first visible match and waits until the page it leads to is open. */
const openFirst =
  (find: (page: Page) => Locator) =>
  async (page: Page): Promise<void> => {
    const before = page.url();
    await find(page).filter({ visible: true }).first().click();
    await page.waitForURL((url) => url.href !== before);
  };

/** Opens the first record of the list on the page. */
const openFirstRecord = openFirst(recordLinks);
/** Opens the first device of the list, then its label print page ("Etiketi yazdır"). */
const openLabel = async (page: Page): Promise<void> => {
  await openFirstRecord(page);
  await openFirst((p) => p.getByRole('link', { name: 'Etiketi yazdır' }))(page);
};
const openFirstArticle = openFirst((page) => page.getByRole('list', { name: ARTICLE_LIST }).getByRole('link'));
/** Opens the first linked incident on a problem page ("İlgili arızalar"). */
const openFirstIncident = openFirst((page) => page.getByRole('link', { name: INCIDENT_LINK }));

const clickButton =
  (name: string) =>
  async (page: Page): Promise<void> => {
    await page.getByRole('button', { name, exact: true }).filter({ visible: true }).first().click();
    await page.getByRole('dialog').waitFor();
  };

const CONFLICT_BANNER = /değişiklikle çakışıyor/;

/** Opens the first change of the list whose detail shows the window conflict banner. */
const openConflictingChange = async (page: Page): Promise<void> => {
  const links = recordLinks(page);
  await links.first().waitFor();
  const hrefs = await links.evaluateAll((elements) => elements.map((element) => element.getAttribute('href') ?? ''));
  for (const href of hrefs) {
    await page.goto(href);
    await page.getByRole('heading', { name: 'Plan', exact: true }).waitFor();
    if (await page.getByText(CONFLICT_BANNER).first().isVisible()) return;
  }
  throw new Error('No change on the list page has a window conflict.');
};

/** The change report card of closed changes tied to an incident they caused. */
const CAUSED_INCIDENTS_CARD = 'Sorun çıkaran değişiklikler';

/** Tickets assigned to the signed-in IT person that are being worked on. */
const MY_WORK_QUEUE = '/workspace/queue?queue=assigned_to_me&status=in_progress';

/** Opens the first ticket of the list and scrolls its "İşlemler" card into view. */
const openWorkActions = async (page: Page): Promise<void> => {
  await openFirstRecord(page);
  await page.getByRole('heading', { name: 'İşlemler' }).scrollIntoViewIfNeeded();
};

/** Home card links of tickets waiting for a rating; they carry `?rate=1` (frontend/src/shared/routes.ts). */
const RATE_LINK = 'a[href*="rate=1"]';
const RATING_QUESTION = 'Bu kayıt nasıl çözüldü?';

/** Opens the first ticket that waits for a rating and scrolls its rating form into view. */
const openRating = async (page: Page): Promise<void> => {
  await openFirst((p) => p.locator(RATE_LINK))(page);
  await page.getByText(RATING_QUESTION, { exact: true }).scrollIntoViewIfNeeded();
};

/** Links of the "Süren kesintiler" section of the workspace; the pilot seed declares one outage on the VPN service. */
const openFirstOutage = openFirst((page) => page.locator('a[href^="/outages/"]'));
const SERVICE_OPTION = 'Yeni bilgisayar istiyorum';
const NEW_CHANGE = 'Yeni değişiklik';
const CHANGE_TEMPLATE_LABEL = 'Şablondan';
const CHANGE_TEMPLATE = 'Aylık işletim sistemi güncellemesi';

/** Picks an option of an Astryx select: a combobox, or a button named "label value" when it has a search box. */
const chooseOption = async (page: Page, label: string, option: string): Promise<void> => {
  const button = new RegExp(`^${label}(?:\\s|$)`);
  await page.getByRole('combobox', { name: label }).or(page.getByRole('button', { name: button })).first().click();
  await page.getByRole('option', { name: option, exact: true }).click();
};

/** Search text of the central search shot; it finds records of several kinds in the pilot seed. */
const SEARCH_TEXT = 'VPN';
const SEARCH_LABEL = 'Ara';

/** Opens the central search dialog and waits until its result groups are shown. */
const openSearch = async (page: Page): Promise<void> => {
  await page.getByRole('button', { name: SEARCH_LABEL, exact: true }).filter({ visible: true }).first().click();
  const dialog = page.getByRole('dialog', { name: SEARCH_LABEL });
  await dialog.waitFor();
  await page.keyboard.type(SEARCH_TEXT);
  await dialog.getByText('Değişiklikler', { exact: true }).waitFor();
};

/** Any non-empty token shows the form; the server checks the token only when the form is sent. */
const SET_PASSWORD_PATH = '/set-password?token=guide-example';
const ME_ROUTE = '**/api/v1/auth/me';

/**
 * Shows the forced password change of a first sign-in. Seed accounts have no temporary password, so the next session
 * answer marks the account as one that must change its password. The next page load gets the real answer again.
 */
const forcePasswordChange = async (page: Page): Promise<void> => {
  await page.route(
    ME_ROUTE,
    async (route) => {
      const response = await route.fetch();
      await route.fulfill({ response, json: { ...(await response.json()), mustChangePassword: true } });
    },
    { times: 1 },
  );
  await page.reload();
  await page.getByRole('button', { name: 'Çıkış yap' }).waitFor();
};

/** The "Hizmet" field of a record detail; its button opens the service picker ("Hizmet seç" or "Hizmeti değiştir"). */
const SERVICE_PICKER_BUTTON = /^(Hizmet seç|Hizmeti değiştir)$/;

/** Opens the first ticket of the list and the service picker on it. */
const openServicePicker = async (page: Page): Promise<void> => {
  await openFirstRecord(page);
  await page.getByRole('button', { name: SERVICE_PICKER_BUTTON }).filter({ visible: true }).first().click();
  await page.getByRole('dialog').waitFor();
};

/** The report card of records by service. */
const SERVICE_REPORT_CARD = 'Hizmete göre';

/** Row button of the admin service list that opens the asset links of a service ("Varlıklar <service>"). */
const SERVICE_ASSETS_BUTTON = /^Varlıklar /;

/** Row buttons of the email template list ("Düzenle <event>"); the edit dialog shows the preview. */
const EDIT_TEMPLATE_BUTTON = /^Düzenle /;
const TEMPLATE_PREVIEW = 'Önizleme';

/** Opens the first email template and scrolls its preview into view. */
const openTemplatePreview = async (page: Page): Promise<void> => {
  await page.getByRole('button', { name: EDIT_TEMPLATE_BUTTON }).filter({ visible: true }).first().click();
  const preview = page.getByRole('dialog').getByRole('group', { name: TEMPLATE_PREVIEW });
  await preview.waitFor();
  await preview.scrollIntoViewIfNeeded();
};

/** Section of the SLA policy page that lists service targets (ADR-0050). */
const SERVICE_TARGETS_HEADING = 'Hizmete özel hedefler';

const BULK_COMPLETE = 'Bağlı arızaları tamamla';

/** Opens the first resolved problem that still has open linked incidents and its bulk completion dialog. */
const openBulkComplete = async (page: Page): Promise<void> => {
  const links = recordLinks(page);
  await links.first().waitFor();
  const hrefs = await links.evaluateAll((elements) => elements.map((element) => element.getAttribute('href') ?? ''));
  for (const href of hrefs) {
    await page.goto(href);
    await page.getByRole('heading', { name: 'İlgili arızalar' }).waitFor();
    const button = page.getByRole('button', { name: BULK_COMPLETE, exact: true }).filter({ visible: true });
    if ((await button.count()) > 0) {
      await button.first().click();
      await page.getByRole('dialog').waitFor();
      return;
    }
  }
  throw new Error('No resolved problem on the list page has open linked incidents.');
};

/** Opens the first message of the inbound mail review queue. */
const openFirstInboundMessage = openFirst((page) => page.locator('a[href^="/inbound-mail/"]'));
/** Opens the record list behind the first report figure (`/reports/:report/list`). */
const openFirstDrilldown = openFirst((page) => page.locator('a[href*="/list?"]'));

/** Seed names the guide shows in its examples (backend Features/Pilot). */
const PILOT_CATEGORY = 'ProteoSM Pilot';

export const MANIFEST: readonly GuideShot[] = [
  // getting-started
  { id: 'login', role: 'guest', path: '/login' },
  { id: 'forgot-password', role: 'guest', path: '/forgot-password' },
  { id: 'set-password', role: 'guest', path: SET_PASSWORD_PATH },
  { id: 'change-password-first', role: 'employee', path: '/change-password', setup: forcePasswordChange },
  { id: 'home', role: 'employee', path: '/' },
  { id: 'search', role: 'admin', path: '/workspace', setup: openSearch },
  { id: 'profile', role: 'employee', path: '/profile' },
  // incidents-and-requests, feedback
  { id: 'tickets-new-incident', role: 'employee', path: '/tickets/new/incident' },
  {
    id: 'tickets-new-request',
    role: 'employee',
    path: '/tickets/new/request',
    setup: async (page) => {
      await chooseOption(page, 'Ne lazım?', SERVICE_OPTION);
    },
  },
  {
    id: 'feedback-incident',
    role: 'employee',
    path: '/tickets/new/incident',
    setup: async (page) => {
      await page.getByLabel(/^Konu/).fill('Rapor sayfası açılmıyor');
      await chooseOption(page, 'Kategori', PILOT_CATEGORY);
    },
  },
  // my-tickets
  { id: 'tickets-list', role: 'employee', path: '/tickets' },
  { id: 'ticket-detail', role: 'employee', path: '/tickets', setup: openFirstRecord },
  { id: 'ticket-rating', role: 'employee', path: '/', setup: openRating },
  // my-assets
  { id: 'my-assets', role: 'employee', path: '/assets/mine' },
  // knowledge-base
  { id: 'knowledge-base', role: 'employee', path: '/kb' },
  { id: 'kb-article', role: 'employee', path: '/kb', setup: openFirstArticle },
  { id: 'kb-new', role: 'it', path: '/kb/new' },
  // it-workspace
  { id: 'workspace', role: 'it', path: '/workspace' },
  { id: 'workspace-queue', role: 'it', path: '/workspace/queue?queue=team' },
  { id: 'ticket-work', role: 'it', path: MY_WORK_QUEUE, setup: openWorkActions },
  { id: 'outage-detail', role: 'it', path: '/workspace', setup: openFirstOutage },
  { id: 'admin-inbound-mail', role: 'admin', path: '/admin/inbound-mail' },
  { id: 'inbound-mail-queue', role: 'admin', path: '/inbound-mail' },
  { id: 'inbound-message', role: 'admin', path: '/inbound-mail', setup: openFirstInboundMessage },
  {
    id: 'ticket-complete',
    role: 'it',
    path: MY_WORK_QUEUE,
    setup: async (page) => {
      await openFirstRecord(page);
      await clickButton('Tamamla')(page);
    },
  },
  // problems
  { id: 'problems-list', role: 'it', path: '/problems?queue=open' },
  { id: 'problem-detail', role: 'it', path: '/problems?status=known_error', setup: openFirstRecord },
  {
    id: 'ticket-problem',
    role: 'it',
    path: '/problems?status=known_error',
    setup: async (page) => {
      await openFirstRecord(page);
      await openFirstIncident(page);
      // The problem page stays on screen until the incident renders; its heading must not be picked up.
      await page.getByRole('heading', { name: 'İlgili arızalar' }).waitFor({ state: 'hidden' });
      await page.getByRole('heading', { name: 'Problem', exact: true }).scrollIntoViewIfNeeded();
    },
  },
  { id: 'problem-bulk-complete', role: 'admin', path: '/problems?status=resolved', setup: openBulkComplete },
  // tasks-and-changes
  { id: 'tasks-list', role: 'it', path: '/tasks?queue=team' },
  { id: 'task-detail', role: 'admin', path: '/tasks?status=in_progress', setup: openFirstRecord },
  { id: 'changes-list', role: 'admin', path: '/changes?queue=open' },
  { id: 'change-detail', role: 'admin', path: '/changes?status=scheduled', setup: openConflictingChange },
  { id: 'change-calendar', role: 'admin', path: '/changes/calendar' },
  {
    id: 'change-new-template',
    role: 'admin',
    path: '/changes',
    setup: async (page) => {
      await clickButton(NEW_CHANGE)(page);
      await chooseOption(page, CHANGE_TEMPLATE_LABEL, CHANGE_TEMPLATE);
    },
  },
  { id: 'admin-change-templates', role: 'admin', path: '/admin/change-templates' },
  // releases
  { id: 'releases-list', role: 'it', path: '/releases' },
  { id: 'release-detail', role: 'admin', path: '/releases?status=in_progress', setup: openFirstRecord },
  // licences
  { id: 'my-software', role: 'employee', path: '/software/mine' },
  { id: 'software-list', role: 'it', path: '/software' },
  { id: 'licences-list', role: 'it', path: '/licences' },
  { id: 'licence-detail', role: 'admin', path: '/licences', setup: openFirstRecord },
  // services
  { id: 'services-list', role: 'it', path: '/services' },
  { id: 'service-detail', role: 'it', path: '/services', setup: openFirstRecord },
  { id: 'ticket-service', role: 'it', path: MY_WORK_QUEUE, setup: openServicePicker },
  {
    id: 'reports-service',
    role: 'it',
    path: '/reports/incidents',
    setup: async (page) => {
      await page.getByText(SERVICE_REPORT_CARD, { exact: true }).first().scrollIntoViewIfNeeded();
    },
  },
  { id: 'admin-services', role: 'admin', path: '/admin/services' },
  {
    id: 'admin-service-assets',
    role: 'admin',
    path: '/admin/services',
    setup: async (page) => {
      await page.getByRole('button', { name: SERVICE_ASSETS_BUTTON }).filter({ visible: true }).first().click();
      await page.getByRole('dialog').waitFor();
    },
  },
  // inventory
  { id: 'assets-list', role: 'it', path: '/assets' },
  { id: 'asset-detail', role: 'it', path: '/assets?status=assigned', setup: openFirstRecord },
  { id: 'asset-new', role: 'it', path: '/assets', setup: clickButton('Yeni cihaz') },
  { id: 'assets-import', role: 'it', path: '/assets/import' },
  { id: 'asset-label', role: 'it', path: '/assets?status=assigned', setup: openLabel },
  // reports
  { id: 'reports-incidents', role: 'it', path: '/reports/incidents' },
  { id: 'reports-changes', role: 'admin', path: '/reports/changes' },
  {
    id: 'reports-changes-caused',
    role: 'admin',
    path: '/reports/changes',
    setup: async (page) => {
      await page.getByText(CAUSED_INCIDENTS_CARD, { exact: true }).scrollIntoViewIfNeeded();
    },
  },
  { id: 'reports-tasks', role: 'admin', path: '/reports/tasks' },
  { id: 'reports-problems', role: 'admin', path: '/reports/problems' },
  { id: 'reports-exports', role: 'it', path: '/reports/exports' },
  { id: 'reports-drilldown', role: 'it', path: '/reports/incidents', setup: openFirstDrilldown },
  // approvals
  { id: 'approvals', role: 'approver', path: '/approvals' },
  // admin-users-and-organization, first-setup
  { id: 'admin-overview', role: 'admin', path: '/admin' },
  { id: 'admin-users', role: 'admin', path: '/admin/users' },
  { id: 'admin-user-new', role: 'admin', path: '/admin/users', setup: clickButton('Yeni kullanıcı') },
  { id: 'admin-departments', role: 'admin', path: '/admin/departments' },
  { id: 'admin-locations', role: 'admin', path: '/admin/locations' },
  { id: 'admin-teams', role: 'admin', path: '/admin/teams' },
  { id: 'admin-audit', role: 'admin', path: '/admin/audit' },
  // admin-catalogs
  { id: 'admin-categories', role: 'admin', path: '/admin/categories' },
  { id: 'admin-request-types', role: 'admin', path: '/admin/request-types' },
  { id: 'admin-service-options', role: 'admin', path: '/admin/service-options' },
  { id: 'admin-brands', role: 'admin', path: '/admin/brands' },
  { id: 'admin-models', role: 'admin', path: '/admin/models' },
  // admin-sla
  { id: 'admin-sla-calendar', role: 'admin', path: '/admin/sla/calendar' },
  { id: 'admin-sla-policy', role: 'admin', path: '/admin/sla/policy' },
  {
    id: 'admin-sla-services',
    role: 'admin',
    path: '/admin/sla/policy',
    setup: async (page) => {
      await page.getByRole('heading', { name: SERVICE_TARGETS_HEADING }).scrollIntoViewIfNeeded();
    },
  },
  // admin-email-and-system
  { id: 'admin-email-templates', role: 'admin', path: '/admin/email-templates' },
  { id: 'admin-email-preview', role: 'admin', path: '/admin/email-templates', setup: openTemplatePreview },
  { id: 'admin-email-sending', role: 'admin', path: '/admin/email-sending' },
  { id: 'admin-email-deliveries', role: 'admin', path: '/admin/email-deliveries' },
  { id: 'admin-monitoring', role: 'admin', path: '/admin/monitoring' },
  { id: 'admin-announcements', role: 'admin', path: '/admin/announcements' },
  { id: 'admin-settings', role: 'admin', path: '/admin/settings' },
  { id: 'admin-system', role: 'admin', path: '/admin/system' },
  { id: 'admin-identity-providers', role: 'admin', path: '/admin/identity-providers' },
];
