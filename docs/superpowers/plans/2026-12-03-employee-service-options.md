# Employee Service Options Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Employees pick a friendly "Ne lazım?" option on the new request page; the option preselects the request type and quietly attaches the owning service, while all request rules still run on the server.

**Architecture:** New `ServiceOption` catalogue entity (Domain → EF config + migration → admin CRUD handlers under `Features/Catalog`, same shape as request types). Employees read a trimmed list from `GET /api/v1/reference/service-options`. `CreateRequestCommand` gains an optional `ServiceOptionId`; the handler checks it and sets the existing `Ticket.ServiceId` from the option. Item 1 (service routing) later routes on that `ServiceId`.

**Tech Stack:** .NET 11, EF Core + Npgsql, FluentValidation, xUnit (Microsoft.Testing.Platform); React 19, TanStack Query, react-hook-form + zod, Astryx, Vitest + MSW.

**Spec:** `docs/superpowers/specs/2026-11-28-backlog-employee-service-options.md` (owner decisions 2026-12-03 at its end)

## Global Constraints

- Requests only in v1: no `kind` column, no incident options.
- Admin writes each option and maps it to exactly one request type (required); service is optional.
- Expected duration (SLA) is never shown or returned.
- Report counts by option: not in v1 (spec marks it optional; no option id is stored on the ticket).
- Employee payload holds only: id, title, summary, request type id, request type name, requires approval. Never team, owner, members, service, assets, internal description or SLA.
- Employee calls to service routes stay 404 (ADR-0036); unchanged.
- English identifiers, DB names, URL paths (`/admin/service-options`); Turkish text only in `frontend/src/shared/i18n/locales/tr/*.json` (ADR-0006). Option titles/summaries are admin data.
- Limits: `ServiceOption.TitleMaxLength = 150`, `ServiceOption.SummaryMaxLength = 300`; `SortOrder` 0..999.
- Title unique by `TurkishText.ToSearchKey` (`NormalizedTitle`), conflict → `ErrorCodes.Duplicate`.
- New error code `ErrorCodes.ServiceOptionTypeMismatch = "tickets.service_option_type_mismatch"` with Turkish text; audit actions `service_options.created|updated|deactivated|reactivated`, entity type `service_option`; `TranslationCoverageTests` must pass.
- `xmin` concurrency like other catalogue tables; stale version → 409 `ConcurrencyConflict`.
- After the endpoint change run `tools/gen-api-types.sh`. Per task: focused tests + `tools/lint.sh`. Full `tools/test.sh`, `tools/e2e.sh`, `tools/ui-qa.sh` once at the end.
- No push/merge without Tugay's approval.

## Review Focus

1. Employee picks an option, then changes the request type by hand → option is cleared in the form; a crafted request with a mismatching pair gets 400 `tickets.service_option_type_mismatch`. (Task 3 + Task 5 tests.)
2. Option's service is deactivated → ticket is still created, without a service; no error. (Task 3 test.)
3. Titles differing only by Turkish case ("İzin" / "izin") → 409 duplicate. (Task 2 test.)
4. No active options → the picker does not render; the request page works exactly as before. (Task 5 test.)
5. Option points to a deactivated request type → hidden from employees, admin list shows `requestTypeActive: false` and a warning token; reactivating the type brings it back. (Task 2 + Task 3 tests.)

---

### Task 1: Domain entity `ServiceOption`

**Files:**
- Create: `backend/src/ProteoSM.Domain/Catalog/ServiceOption.cs`
- Test: `backend/tests/ProteoSM.Domain.Tests/CatalogTests.cs` (add cases)

**Interfaces:**
- Produces: `ServiceOption : Entity` with `Title`, `NormalizedTitle`, `Summary` (`string?`), `RequestTypeId` (`Guid`), `ServiceId` (`Guid?`), `SortOrder` (`int`), `IsActive`; `static ServiceOption Create(string title, string? summary, Guid requestTypeId, Guid? serviceId, int sortOrder)`; `void Update(string title, string? summary, Guid requestTypeId, Guid? serviceId, int sortOrder)`; `Deactivate()`, `Reactivate()`; constants `TitleMaxLength = 150`, `SummaryMaxLength = 300`, `MaxSortOrder = 999`.

- [ ] **Step 1: Failing tests** in `CatalogTests`:
  - `Service_option_trims_title_and_sets_search_key`: `Create("  VPN erişimi ", "  ", typeId, null, 10)` → `Title == "VPN erişimi"`, `NormalizedTitle == TurkishText.ToSearchKey("VPN erişimi")`, `Summary == null` (blank → null), `IsActive`.
  - `Service_option_deactivates_and_reactivates`.
- [ ] **Step 2:** `dotnet test --solution backend/ProteoSM.slnx --filter-class "*CatalogTests"` → FAIL (type missing).
- [ ] **Step 3:** Implement, mirroring `RequestType` (private ctor, trimming, `TurkishText.ToSearchKey`).
- [ ] **Step 4:** Same command → PASS.
- [ ] **Step 5:** Commit `feat(domain): service option entity`.

### Task 2: Admin API for service options

**Files:**
- Modify: `backend/src/ProteoSM.Infrastructure/Persistence/Configurations/CatalogConfigurations.cs` (add `ServiceOptionConfiguration`: table `service_options`, unique index on `normalized_title`, FK `request_type_id` → `request_types` Restrict, FK `service_id` → `services` Restrict, index `(is_active, sort_order)`, `xmin` version as in `RequestTypeConfiguration`)
- Modify: `AppDbContext.cs`, `IAppDbContext.cs` (`DbSet<ServiceOption> ServiceOptions`)
- Create: migration via `tools/add-migration.sh ServiceOptions` (additive only: new table)
- Modify: `backend/src/ProteoSM.Domain/Audit/AuditActions.cs`, `AuditEntityTypes.cs` (constants above)
- Create: `backend/src/ProteoSM.Application/Features/Catalog/ServiceOptions.cs`
- Modify: `backend/src/ProteoSM.Api/Http/ApiRoutes.cs` (`ServiceOptions = "/service-options"`), `backend/src/ProteoSM.Api/Endpoints/Admin/CatalogEndpoints.cs` (group tag `"Admin: Service options"`)
- Modify: Turkish audit texts in the locale file that holds `request_types.created` (find with grep)
- Test: `backend/tests/ProteoSM.Api.IntegrationTests/Admin/ServiceOptionAdminTests.cs`

**Interfaces:**
- Consumes: Task 1 entity.
- Produces (records in `ServiceOptions.cs`):
  - `ServiceOptionItem(Guid Id, string Title, string? Summary, Guid RequestTypeId, string RequestTypeName, bool RequestTypeActive, Guid? ServiceId, string? ServiceName, int SortOrder, bool IsActive, uint Version)`
  - `CreateServiceOptionCommand(string Title, string? Summary, Guid RequestTypeId, Guid? ServiceId, int SortOrder)`
  - `UpdateServiceOptionCommand(Guid Id, uint Version, string Title, string? Summary, Guid RequestTypeId, Guid? ServiceId, int SortOrder)` + API body `UpdateServiceOptionRequest(uint Version, string Title, string? Summary, Guid RequestTypeId, Guid? ServiceId, int SortOrder)`
  - `SetServiceOptionActiveCommand(Guid Id, uint Version, bool IsActive)`
  - Handlers `ListServiceOptionsHandler`, `CreateServiceOptionHandler`, `UpdateServiceOptionHandler`, `SetServiceOptionActiveHandler` (`HandleAsync(command, ct)`).
  - Routes (admin only, like request types): `GET/POST /api/v1/admin/service-options`, `PUT /{id}`, `POST /{id}/deactivate`, `POST /{id}/reactivate`.
- Rules: on create/update the request type must exist and be active, the service (if given) must exist and be active → else 400 `ReferenceInactive`. List order: `SortOrder`, then `NormalizedTitle`. Every write audits.

- [ ] **Step 1: Failing integration tests** in `ServiceOptionAdminTests`:
  - `Admin_creates_lists_and_updates_an_option`: POST `{title:"VPN erişimi", requestTypeId, serviceId, sortOrder:10}` → 201; GET list item has `requestTypeName`, `serviceName`, `requestTypeActive == true`; PUT with returned version → 200, new title.
  - `Titles_are_unique_ignoring_turkish_case`: "İzin talebi" then "izin TALEBİ" → 409 `common.duplicate`.
  - `Inactive_request_type_or_service_is_refused`: deactivated type → 400 `common.reference_inactive`; same for deactivated service.
  - `Deactivated_request_type_is_flagged_in_the_list`: create option, deactivate its type → list item `requestTypeActive == false`.
  - `Stale_version_conflicts`: PUT with old version → 409 `concurrency.conflict`.
  - `Non_admin_gets_403`: IT staff and employee → 403 on GET.
  - `Writes_are_audited`: audit rows `service_options.created`, `service_options.deactivated`.
- [ ] **Step 2:** `dotnet test --solution backend/ProteoSM.slnx --filter-class "*ServiceOptionAdminTests"` → FAIL.
- [ ] **Step 3:** Implement config, migration, handlers, validators (`Title` NotEmpty/max 150, `Summary` max 300, `RequestTypeId` NotEmpty, `SortOrder` 0..999), endpoints, audit constants and texts.
- [ ] **Step 4:** Same filter → PASS; `--filter-class "*TranslationCoverageTests"` → PASS; check migration `Up()` only creates `service_options`.
- [ ] **Step 5:** `tools/gen-api-types.sh`, `tools/lint.sh` → exit 0. Commit `feat(catalog): admin service options`.

### Task 3: Employee list and request create with an option

**Files:**
- Modify: `backend/src/ProteoSM.Application/Features/Reference/ReferenceLists.cs` (`ReferenceServiceOption`, `ListReferenceServiceOptionsHandler`)
- Modify: `backend/src/ProteoSM.Api/Endpoints/ReferenceEndpoints.cs` (`GET /service-options`, every signed-in user)
- Modify: `backend/src/ProteoSM.Application/Features/Tickets/CreateTicket.cs` (`CreateRequestCommand` adds `Guid? ServiceOptionId = null` as last parameter)
- Modify: `backend/src/ProteoSM.Domain/Common/ErrorCodes.cs` + `frontend/src/shared/i18n/locales/tr/errors.json` (`tickets.service_option_type_mismatch`: "Seçilen hizmet seçeneği bu talep tipine ait değil.")
- Test: `backend/tests/ProteoSM.Api.IntegrationTests/Reference/ReferenceTests.cs`, `backend/tests/ProteoSM.Api.IntegrationTests/Tickets/ServiceOptionRequestTests.cs`

**Interfaces:**
- Consumes: Task 2 `DbSet<ServiceOption>`.
- Produces: `ReferenceServiceOption(Guid Id, string Title, string? Summary, Guid RequestTypeId, string RequestTypeName, bool RequiresApproval)`; list = active options whose request type is active, ordered `SortOrder`, `NormalizedTitle`. Create rule: option given → must be active (else 400 `ReferenceInactive`) and `option.RequestTypeId == command.RequestTypeId` (else 400 `ServiceOptionTypeMismatch`); then `ticket.SetService(option.ServiceId, now)` only when that service is active. No new ticket column.

- [ ] **Step 1: Failing tests:**
  - `Employee_option_list_has_no_internal_fields` (ReferenceTests): employee GET → JSON objects have exactly the keys `id,title,summary,requestTypeId,requestTypeName,requiresApproval`.
  - `Options_with_inactive_type_or_inactive_option_are_hidden`: deactivate type → option missing; reactivate → back; deactivate option → missing.
  - `Employee_still_gets_404_on_service_routes`: GET `/api/v1/services` as employee → 404 (guards ADR-0036 next to the new list).
  - `Request_with_option_sets_the_service` (ServiceOptionRequestTests): employee POST `/api/v1/tickets/requests` with `serviceOptionId` → 201; ticket read as IT shows `serviceId == option.ServiceId`; employee DTO has no service field; approval rules unchanged (type with `requiresApproval` → status OnHold).
  - `Mismatching_option_and_type_is_refused`: option for type A, body type B → 400 `tickets.service_option_type_mismatch`.
  - `Inactive_option_is_refused`: → 400 `common.reference_inactive`.
  - `Option_with_inactive_service_creates_ticket_without_service`.
  - `Deactivating_an_option_keeps_existing_tickets`: ticket's `serviceId` unchanged after option deactivation.
- [ ] **Step 2:** `--filter-class "*ServiceOptionRequestTests"` and `"*ReferenceTests"` → FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Same filters + `*TranslationCoverageTests` → PASS.
- [ ] **Step 5:** `tools/gen-api-types.sh`, `tools/lint.sh` → exit 0. Commit `feat(tickets): employees request through service options`.

### Task 4: Admin page `/admin/service-options`

**Files:**
- Create: `frontend/src/features/admin/catalog/ServiceOptionsPage.tsx` (pattern: `RequestTypesPage.tsx` — `DataList`, `ListToolbar`, status filter, `FormDialog`, `RecordActions`, `ActiveToken`)
- Modify: `frontend/src/features/admin/catalog/api.ts` (`useServiceOptions`, `useCreateServiceOption`, `useUpdateServiceOption`, `useSetServiceOptionActive`)
- Modify: `frontend/src/shared/routes.ts` (`adminServiceOptions: '/admin/service-options'`), `frontend/src/shared/navigation/routeMeta.ts` (group `serviceCatalog`, `menu: { order: 25 }`, icon `list`), `frontend/src/app/adminRouter.tsx`
- Modify: `frontend/src/shared/i18n/locales/tr/admin.json` (`routes.adminServiceOptions: "Hizmet seçenekleri"`, column and field labels, `requestTypeInactive: "Talep tipi pasif"`, empty state "Henüz hizmet seçeneği yok. İlk seçeneği ekleyin.")
- Test: `frontend/src/features/admin/catalog/CatalogPages.test.tsx`, `frontend/src/features/admin/listStates.test.tsx` (add row)

**Interfaces:**
- Consumes: Task 2 routes via generated `schema.d.ts`.
- Columns: Başlık, Talep tipi (with "Talep tipi pasif" token when `requestTypeActive` false), Hizmet, Sıra, Durum. Form: title, summary (multi-line), request type selector (active types), service selector (active services, optional "Yok"), sort order.

- [ ] **Step 1: Failing tests:** `it('creates a service option mapped to a request type')` posts `{title, summary, requestTypeId, serviceId, sortOrder}`; `it('flags an option whose request type is inactive')` shows "Talep tipi pasif"; listStates row with the empty-state text.
- [ ] **Step 2:** `cd frontend && npx vitest run src/features/admin/catalog src/features/admin/listStates.test.tsx` → FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Same command → PASS; `tools/lint.sh` → exit 0.
- [ ] **Step 5:** Commit `feat(admin): service options page`.

### Task 5: "Ne lazım?" on the new request page

**Files:**
- Modify: `frontend/src/features/tickets/api.ts` (`useReferenceServiceOptions`; `NewTicketInput.serviceOptionId: string | null`, sent on requests only)
- Modify: `frontend/src/features/tickets/NewTicketPage.tsx`
- Modify: `frontend/src/shared/i18n/locales/tr/tickets.json` (`new.serviceOption: "Ne lazım?"`, `new.serviceOptionOther: "Diğer (talep tipini kendim seçeyim)"`)
- Test: `frontend/src/features/tickets/NewTicketPage.test.tsx`

**Interfaces:**
- Consumes: Task 3 `GET /api/v1/reference/service-options`, `serviceOptionId` on `POST /api/v1/tickets/requests`.
- Behaviour: request kind only. Form field `serviceOptionId` (default `NO_SELECTION` = "Diğer"), rendered above the request type only when the list is non-empty. Choosing an option sets `requestTypeId` to the option's type and shows its `summary` as the field description; the existing approval hint follows from the type. Changing `requestTypeId` to another type resets `serviceOptionId` to `NO_SELECTION`. Submit sends `serviceOptionId` or `null`.

- [ ] **Step 1: Failing tests:**
  - `preselects the request type from the chosen option and shows the approval hint`.
  - `clears the option when the request type is changed by hand` → POST body `serviceOptionId: null`.
  - `sends the option id with the request`.
  - `hides the picker when there are no options` (and on the incident page).
- [ ] **Step 2:** `cd frontend && npx vitest run src/features/tickets/NewTicketPage.test.tsx` → FAIL.
- [ ] **Step 3:** Implement with `FormSelector` + `setValue`; no inline styles, no px.
- [ ] **Step 4:** Same command → PASS; `tools/lint.sh` → exit 0.
- [ ] **Step 5:** Commit `feat(tickets): pick a service option on new requests`.

### Task 6: ADR and phase-end gates

**Files:**
- Create: `docs/adr/0048-employee-service-options.md` (template `~/.claude/templates/adr-template.md`; decision: admin-written options mapped to one request type, requests only, option sets `Ticket.ServiceId`, employee DTO trimmed; alternative: options generated from request types — rejected by Tugay; cite commits of Tasks 2–3; links ADR-0009, ADR-0036, ADR-0006)
- Modify: `docs/adr/README.md` (row 0048)

- [ ] **Step 1:** Write ADR + index row. Commit `docs(adr): 0048 employee service options`.
- [ ] **Step 2:** Long gates once: `tools/test.sh` (coverage gates), stop dev services, `tools/e2e.sh`, `tools/ui-qa.sh` (new admin screen in light/dark, phone/desktop; `problems.txt` empty), restart dev services. Each exit 0.
- [ ] **Step 3:** Name the docs needing a line (`capabilities.md`, user guide request page + admin catalogue) in the final report; do not edit them unasked.
