# Dynamic Multi-LDAP and Multi-SSO Implementation Plan

**Goal:** Several LDAP/AD and OpenID Connect providers sign users in at the same time, managed in the admin panel without a restart.

**Architecture:** Provider rows in PostgreSQL replace the single `auth_settings` row. A scheme provider reads OIDC schemes from those rows; LDAP uses the chosen provider's server list. `external_identities` replaces the two id columns on `users`.

**Tech Stack:** .NET 11, EF Core + Npgsql, PostgreSQL 17, React 19 + TypeScript, Astryx.

**Spec:** `docs/superpowers/specs/2026-12-22-dynamic-multi-authentication-design.md` (approved 2026-12-22)

**Execution:** in one session, task by task. Per task: failing test, code, focused tests, `tools/lint.sh`, review of the diff, local commit. Long runs only in Task 8.

## Global Constraints

- No new package, service or container. No SAML, SCIM, MFA engine, new roles.
- No plain LDAP. TLS certificate checks are never switched off.
- Secrets: Data Protection purpose `ProteoSM.AuthSettings` unchanged; never in API responses, audit or logs.
- `auth_settings`, `users.entra_object_id` and `users.ldap_object_guid` stay in the database in this release.
- Users keep id, role, organization, tickets, assets and audit history.
- Zero warnings, no lint-disable, named constants, English code, Turkish only in `locales/tr/*.json`.
- Every new error code and audit action has a Turkish text (`TranslationCoverageTests`).
- Do not migrate the pilot or dev database by hand; tests create their own databases.

## Review Focus

- A provider whose secret no longer decrypts: other requests and other providers keep working (Task 4).
- A domain typed as `@Şirket.com` or with a trailing dot: stored once in punycode, conflicts found (Task 1).
- Two admins enable or edit providers at the same time: one gets the version conflict, no half-saved row (Task 5).
- A user name such as `RCEN\ali` or one with spaces: treated as "no domain", never an error page (Task 6).
- A browser still running the old frontend after the update: sign-in shows a normal error, not a crash (Task 6).

---

### Task 1: Provider model, tables and migration

**Files:** create `backend/src/ProteoSM.Domain/Auth/{AuthProvider,AuthProviderType,AuthProviderDomain,LdapProviderSettings,LdapProviderServer,OidcProviderSettings,EmailDomain}.cs`, `backend/src/ProteoSM.Domain/Users/ExternalIdentity.cs`, `Persistence/Configurations/AuthProviderConfigurations.cs`, `ExternalIdentityConfiguration.cs`, migrations `AuthProviders` and `AuthProvidersBackfill`; modify `AppDbContext.cs`, `IAppDbContext.cs`, `ErrorCodes.cs`, `errors.json`; tests `Domain.Tests/Auth/AuthProviderTests.cs`, `Api.IntegrationTests/Persistence/AuthProvidersMigrationTests.cs`.

**Produces:**
- `enum AuthProviderType { Local, Ldap, Entra, Oidc }`
- `AuthProvider : Entity` with `static readonly Guid LocalId`, `CreateLdap/CreateEntra/CreateOidc(string displayName, …, DateTimeOffset now)`, `Rename`, `UpdateLdap(LdapProviderValues, now)`, `UpdateOidc(OidcProviderValues, now)`, `SetDomains(IReadOnlyList<ProviderDomainValue(string Domain, bool IsDefault)>, now)`, `RecordTest(bool ok, string? errorCode, now)`, `Enable(now)`, `Disable(now)`, `bool IsTested`, `int ConfigVersion`, `int? TestedVersion`
- `EmailDomain.Normalize(string) : string?` and `EmailDomain.Of(string identifier) : string?`
- `ExternalIdentity.Create(Guid userId, Guid providerId, string authorityKey, string subjectId, now)`; `AuthorityKeys.Entra(tenantId)`, `.Ldap(providerId)`, `.Oidc(issuer)`

- [x] Domain tests: enabling untested throws `auth_providers.not_tested`; any settings change raises `ConfigVersion` and makes `IsTested` false; a rename or domain change does not; Local is always tested; a null secret keeps the stored one; mutable unique id attributes (`mail`, `uid`, `cn`, `sAMAccountName`, `userPrincipalName`) throw; domains normalize to punycode, lower case, distinct.
- [x] Domain code, tests green.
- [x] Configurations and migration `AuthProviders` (`tools/add-migration.sh`): key (`domain`, `provider_id`), unique `domain` where `is_default`, unique (`authority_key`, `subject_id`), unique (`user_id`, `authority_key`), unique (`provider_id`, `position`), check constraints for `type` and `security`.
- [x] Migration tests from `StatusCheckConstraints`: (a) active LDAP plus configured, inactive Entra; (b) active Entra with a linked user; (c) Local, nothing configured gives only the `local` row; (d) linked users with an empty section still get a disabled provider and their identity. Assert ciphertext equal, user row equal, enabled and tested flags per spec section 6.
- [x] Migration `AuthProvidersBackfill`, tests green; `Down` removes only the new rows.
- [x] Commit `feat(auth): provider tables and migration of the login settings`.

### Task 2: External identities and link rules

**Files:** modify `Features/Auth/Directory/{DirectoryIdentity,DirectorySignInHandler}.cs`, `User.cs`; migration `UserIdentityLinkPermission` (`users.identity_link_allowed_until`, nullable); tests `Api.IntegrationTests/Auth/IdentityLinkTests.cs`, `DirectorySignInTests.cs`.

**Produces:** `DirectoryIdentity(Guid ProviderId, string AuthorityKey, string SubjectId, string Email, string FirstName, string LastName)`; `User.AllowIdentityLink(now)` (24 hours), `User.CanLinkIdentity(now)`; the permission is used up by one link.

- [x] Tests: known identity signs in after an email change; first link by email works; refused when the user has another identity, when the domain is mapped but not to this provider (known identity too, also when the mapped provider is disabled), when an OIDC domain is not listed, when an authorised alternative meets an existing user without permission, when inactive, when an admin has a local password; the permission allows the admin case, the alternative and a second identity once, not after 24 hours, and never lifts the domain rule; an authorised alternative creates a new employee; two parallel first sign-ins create one user; refusals change nothing and are audited.
- [x] Code, tests green, commit `feat(auth): identities per provider and strict account linking`.

### Task 3: LDAP per provider

**Files:** modify `ILdapDirectory.cs`, `NovellLdapDirectory.cs`, `LdapLoginHandler.cs`, `LdapSignInThrottle.cs`, `FakeLdapDirectory.cs`; create `Infrastructure/Identity/LdapServerSelector.cs`; tests `LdapLoginTests.cs`, `Infrastructure/LdapFailoverTests.cs`.

**Produces:** `LdapConnectionSettings(Guid ProviderId, IReadOnlyList<LdapServer> Servers, LdapSecurity Security, string BaseDn, string BindDn, string BindPassword, string? UserFilter, LdapAttributeMap Attributes, TimeSpan Timeout)`; `LdapLoginCommand(Guid ProviderId, string Identifier, string Password)`; `LdapStatus.CertificateInvalid`.

- [ ] Tests: three providers, a wrong password calls exactly one; failover on refused connection and timeout; no failover on a wrong password, missing user or invalid certificate; a failed server is skipped for 60 s; the filter is escaped with custom attributes; the throttle locks per provider; a test checks every server.
- [ ] Code, tests green, commit `feat(auth): several LDAP providers with failover between their own servers`.

### Task 4: OIDC per provider

**Files:** replace `Api/Auth/EntraAuthentication.cs` with `Api/Auth/OidcAuthentication.cs` and `Api/Auth/ProviderSchemeProvider.cs`; create `Infrastructure/Net/OutboundTargetPolicy.cs` (moved from `SmtpTargetPolicy`), `Application/Features/Auth/Directory/OidcIdentityMapper.cs`, `Infrastructure/Identity/OidcConnectionTester.cs`; modify `EntraIdentityMapper.cs`, `EntraSignInHandler.cs`, `ILoginProviderCache.cs`; tests `Auth/OidcProvidersTests.cs`, `Application.Tests/Auth/OidcIdentityMapperTests.cs`.

**Produces:** `OidcSchemes.NameFor(Guid)`, `OidcSchemes.CallbackPathFor(AuthProvider)`, `ILoginProviderCache.Invalidate(Guid providerId)`, `IOidcConnectionTester.TestAsync(OidcProviderSettings, string secret, ct) : OidcTestResult(bool Ok, string? ErrorCode, bool SecretConfirmed)`.

- [ ] Tests: two Entra tenants and two generic providers sign in together; state of provider A refused at B's callback; wrong issuer, audience and tenant refused; unverified email refused; the legacy callback works for the migrated provider only; a disabled provider's callback goes to `/login?error=sso`; an undecryptable secret leaves `/api/v1/health` and other providers working; metadata, link-local and redirecting authorities refused.
- [ ] Code, tests green, commit `feat(auth): several OpenID Connect providers from the database`.

### Task 5: Provider administration

**Files:** create `Application/Features/Auth/Providers/*`, `Api/Endpoints/Admin/AuthProviderEndpoints.cs`; modify `LastAdminGuard.cs`, `AuditActions.cs`, `SerializationLocks.cs`; tests `Auth/AuthProviderAdminTests.cs`.

**Produces:** the endpoints of spec section 10; error codes `auth_providers.not_tested`, `.domain_default_taken`, `.alternative_not_confirmed`, `.name_taken`, `.enabled`, `.no_local_admin`.

- [ ] Tests: no secret in any response or audit row; enabling untested refused; a failed test of an enabled provider leaves the stored settings unchanged; a second default for a domain 409, also with a disabled provider; moving the default in one request works; an alternative without the confirmation refused, with it audited; delete only when disabled; no step may leave zero active admins with a local password; stale version 409; changes are used by the next sign-in in the same host; non-admins get 403.
- [ ] Code under `SerializationLocks.AuthProviders`, tests green, commit `feat(auth): administration of login providers`.

### Task 6: Routing, Local rules, removal of the old path

**Files:** create `Application/Features/Auth/SignInRouting.cs`; modify `Login.cs`, `CreateUser.cs`, `DispatchOutbox.cs`, `GetMe.cs`, `AuthEndpoints.cs`; delete `Features/Auth/Settings/*`, `AuthSettingsEndpoints.cs`; tests `Auth/SignInRoutingTests.cs`, rewritten `LoginMethodSwitchTests.cs`.

**Produces:** `SignInRouting.RouteAsync(string identifier, ct) : SignInRoute(SignInRouteKind Kind, IReadOnlyList<PublicProvider> Providers)`; `SignInRouting.UsesLocalPasswordAsync(string email, UserRole role, ct) : bool`.

- [ ] Tests: a domain goes to its default; alternatives are listed, never started on their own; a disabled default leaves only the choice; same answer for known and unknown users; no domain gives the choice, one provider is used directly; no fallback after a failed provider; Local off refuses non-admins and accepts admins; a user of a mapped domain cannot use a local password or get a reset mail; `CreateUser` follows the same rule; an open session continues after its provider is disabled while a new sign-in is refused; a deactivated user's session ends.
- [ ] Code, tests green, `tools/gen-api-types.sh`, commit `feat(auth): sign-in routing by email domain`.

### Task 7: Frontend

**Files:** `frontend/src/features/admin/auth/*` (list, LDAP, Entra and OIDC forms), `features/auth/LoginPage.tsx`, `features/admin/users/*`, routes, route metadata, `locales/tr/*.json`. Follow `frontend/CLAUDE.md`.

- [ ] Tests: list states; forms never show a secret; enable is off until tested; disable dialog says open sessions continue; the login page is one-step with one provider and identifier-first with several; provider choice; identities section with remove and allow-link.
- [ ] Code, tests and lint green, commit `feat(auth): identity provider screens and identifier-first login`.

### Task 8: Whole-system checks and documents

- [ ] E2E for the provider screen, login and emergency admin; `tools/e2e.sh`, `tools/ui-qa.sh`.
- [ ] `tools/directory-contract-test.sh` with two directories and two issuers; `tools/rollback-drill.sh`.
- [ ] `tools/build.sh`; restart the dev services.
- [ ] ADR-0063, ADR-0030 superseded, index; `README.md`, `capabilities.md`, `SECURITY.md`, `docs/operations.md`.
- [ ] Review of the whole branch; report open risks and everything not run. Push and merge only after approval.
