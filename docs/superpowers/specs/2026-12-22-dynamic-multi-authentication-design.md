# Dynamic Multi-LDAP and Multi-SSO: Design and Implementation Plan

**Date**: 2026-12-22
**Status**: approved by Tugay İLTUŞ on 2026-12-22
**Branch**: `feature/dynamic-multi-authentication`
**Changes an accepted decision**: ADR-0030 allows exactly one active login method. ADR-0063 will supersede it.

## 1. Goal and limits

One installation signs users in through any number of LDAP/AD directories and OpenID Connect providers at the
same time. An admin manages them in the admin panel; no code change, rebuild, redeploy or restart.

Not in scope: an identity server of our own, SAML, SCIM, a new MFA engine, multi-tenancy, new roles, new services,
new containers, new packages. Existing packages stay: `Microsoft.AspNetCore.Authentication.OpenIdConnect`,
`Novell.Directory.Ldap.NETStandard`.

## 2. What exists today

| Part | Today | Effect on this work |
| --- | --- | --- |
| `AuthSettings` | One row: active method, one Entra tenant, one LDAP server, one test fingerprint per provider | Becomes many provider rows |
| `EntraAuthentication` | One static scheme `entra`, options from the row, cache dropped on save | Schemes must come from the database |
| `NovellLdapDirectory` | One host, 10 s timeout, fixed AD attributes; every non-credential error is `Unavailable` | Server list, attribute map, finer error kinds |
| `DirectorySignInHandler` | Matches the stored id, else links by email, else creates an employee | Email link must not cross providers |
| `users.entra_object_id`, `users.ldap_object_guid` | Globally unique, no tenant or provider; the Entra value is the object id only | Replaced by `external_identities` |
| `LdapSignInThrottle` | Keys `ldap:{identifier}` and `ldap-account:{externalId}` | Keys need the provider id |
| `Login`, `CreateUser`, `DispatchOutbox` | Rule "method is not Local" | Rule per user and email domain |
| Session cookie | Holds user id, role, security stamp; the user is re-read on every request | No change |
| Contract tests | OpenLDAP and a mock OIDC server in Docker | Extended; a real Entra tenant and a real AD were never tested |

Rules that stay as they are: tenant, guest and allowed-domain checks of `EntraIdentityMapper`; code flow with PKCE;
issuer, audience, signature, state and nonce checks; RFC 4515 escaping; no plain LDAP; TLS certificate checks
(internal CA through ADR-0059); per-IP rate limits; CSRF; audit; local emergency admin; constant-cost local login.

## 3. Technical risks

| # | Risk | Answer |
| --- | --- | --- |
| R1 | The authentication middleware initializes every request-handler scheme on every request. One broken provider (for example a secret that no longer decrypts) would fail the whole application. | The scheme provider returns OIDC schemes only for paths under `/api/v1/auth/oidc/` |
| R2 | Account takeover: the admin of directory B creates an account with the email of a user of directory A | No automatic link when the user already has an identity, or when the provider is not the default of the email domain (section 7) |
| R3 | An existing Entra registration knows only the redirect URI `/api/v1/auth/oidc/callback` | The migrated provider keeps that path; new providers get their own |
| R4 | Password sent to several directories; AD account lockout | One provider per attempt; after a password was sent, no second server is tried |
| R5 | SSRF through the authority or discovery URL and the endpoints named in the discovery document | HTTPS only, no redirects, address check at connect time (section 9) |
| R6 | Old test fingerprints cannot be recomputed in SQL | Replaced by `config_version` / `tested_version` |
| R7 | Every admin locked out | At least one active admin with a local password is required for each risky step |
| R8 | A mutable unique id (`mail`, `uid`) lets a renamed account take over another | Mutable attributes are refused; the attribute is fixed once identities exist |
| R9 | Providers differ from the standard | Claim names are settings; support is claimed only for tested providers |

## 4. Architecture

### 4.1 Provider storage

| Option | For | Against |
| --- | --- | --- |
| **A. Common table plus typed settings tables (chosen)** | Real columns, constraints and unique indexes; fits the EF Core style of the project | Five small tables |
| B. One table with a `jsonb` settings column | Few tables | Validation, migration and encryption of fields inside JSON; weaker constraints |
| C. One wide table with nullable columns | Simplest query | Every type adds nullable columns; server list still needs a table |

### 4.2 Dynamic OIDC schemes

| Option | For | Against |
| --- | --- | --- |
| **A. Own `AuthenticationSchemeProvider` that reads provider rows (chosen)** | The database is the only truth; nothing to load at startup | One small class overriding `GetSchemeAsync` and `GetRequestHandlerSchemesAsync` |
| B. `TryAddScheme` / `RemoveScheme` on save | Shown in the ASP.NET Core sample | State in memory; must be loaded at startup and kept in step in every process |
| C. Own OIDC client code | Full control | Forbidden by the brief and unsafe |

How A works:

- Scheme name `oidc-{providerId}`; callback `/api/v1/auth/oidc/{providerId}/callback`.
- Options are built per scheme name through the existing `IConfigureNamedOptions` pattern. State protection uses the
  scheme name, so a response of provider A is not accepted by provider B.
- A save drops the options of that provider only (`ILoginProviderCache.Invalidate(providerId)`). The provider list is
  cached for at most 30 s, so a second API process would also follow; the shipped stack runs one.
- A callback for a disabled or removed provider ends at `/login?error=sso`.

## 5. Sign-in flow

1. The user types an email or user name. `POST /api/v1/auth/route` answers from the domain only. It never reads
   `users`, so it cannot tell whether an account exists.
2. The domain has an enabled default provider: OIDC redirects, LDAP shows the password field. Enabled alternatives of
   that domain, if any, are offered as a manual choice ("another way to sign in"); an OIDC default then waits for a click
   instead of redirecting at once.
3. The domain is mapped but its default is missing or disabled: the user picks from the enabled alternatives. With none,
   the general message. An alternative is never started on its own, not even when it is the only one left.
4. No domain, or an unmapped one: exactly one usable provider is used directly; with several, the user picks from their names.
5. The chosen provider alone decides. No fallback to another provider or to Local after a failure of any kind.
6. Success creates the same ProteoSM session as today.

### Several providers for one domain

Added on 2026-12-22 at the owner's request; it replaces "one domain, one provider".

- A domain may be mapped to several providers. At most one of them is the default for automatic routing.
- Every other mapping is an alternative that an admin has authorised for that domain. No mapping means not allowed.
- The server checks this at every sign-in, for known identities too, and not only on the login page: when the email domain
  is mapped to any provider, enabled or not, the signing provider must be mapped to it. Picking another provider by
  hand, or calling its address directly, is refused.
- Security of an alternative: ProteoSM does not see the MFA policy of a provider. Therefore a new mapping to a domain
  that already has one starts as "not authorised" until the admin confirms a warning that the alternative may lack the
  MFA of the default provider. The confirmation is part of the request, and it is audited.
- Local is never an alternative for a domain with an enabled external provider. The emergency admin sign-in stays.

An installation with one provider keeps its present one-step form, so nothing changes for its users.

**Local** is a built-in provider that cannot be removed. Enabled: users with a local password may use it, except users
whose email domain belongs to an enabled external provider. Disabled: active admins only, as today. The
"Yerel yönetici girişi" link always stays.

The same rule decides three other places: `CreateUser` gives a password only when the user would sign in locally;
forgot-password mails go only to admins and local users; the "set your password" mail is sent when Local is enabled.

## 6. Database

| Table | Main columns | Constraints |
| --- | --- | --- |
| `auth_providers` | `id`, `type` (local, ldap, entra, oidc), `display_name`, `is_enabled`, `display_order`, `config_version`, `tested_version`, `last_test_at`, `last_test_ok`, `last_test_error`, `last_successful_test_at`, `created_at`, `updated_at` | Unique display name; one `local` row; `xmin` |
| `auth_provider_domains` | `domain` (lower case, punycode), `provider_id`, `is_default` | Key (`domain`, `provider_id`); **unique `domain` where `is_default`**, over all providers, enabled or not |
| `ldap_provider_settings` | `provider_id`, `security`, `base_dn`, `bind_dn`, `bind_password_protected`, `user_filter`, `username_attribute`, `email_attribute`, `first_name_attribute`, `last_name_attribute`, `unique_id_attribute`, `timeout_seconds` | 1:1 |
| `ldap_provider_servers` | `provider_id`, `position`, `host`, `port` | Unique (`provider_id`, `position`) |
| `oidc_provider_settings` | `provider_id`, `tenant_id` (Entra), `authority`, `discovery_url`, `client_id`, `client_secret_protected`, `scopes`, claim names, `require_verified_email`, `uses_legacy_callback` | 1:1; at most one legacy callback |
| `external_identities` | `id`, `user_id`, `provider_id`, `authority_key`, `subject_id`, `linked_at`, `last_sign_in_at` | **Unique (`authority_key`, `subject_id`)**; unique (`user_id`, `authority_key`); indexes on `user_id` and `provider_id` |

`authority_key` and `subject_id`: OIDC uses the verified issuer and `sub`; Entra uses `entra:{tid}` and `oid`; LDAP uses
`ldap:{providerId}` and `objectGUID` or the configured permanent id.

The domain list serves routing and the allowed-domain check of section 5. Two lists would have to be equal in every valid
setup. An OIDC provider accepts only mapped domains; an LDAP provider also accepts a domain that no provider has.

### Migration

Two migrations: `AuthProviders` (schema) and `AuthProvidersBackfill` (data).

1. Create the `local` row; enabled only when the present method is Local.
2. A configured Entra section becomes one `entra` provider with its allowed domains, each as the default, and `uses_legacy_callback = true`.
3. A configured LDAP section becomes one `ldap` provider with one server and today's AD attributes.
4. The provider of the active method is enabled and counts as tested. Others are disabled and need a new test.
5. Encrypted values are copied unchanged; the Data Protection purpose `ProteoSM.AuthSettings` stays, so they still decrypt.
6. `entra_object_id` and `ldap_object_guid` become `external_identities` rows. If linked users exist but the section is
   empty, a disabled provider row is still created, so no link is lost.
7. `users` rows are not changed: ids, roles, tickets, assets, teams and audit history stay.

**Rollback:** `auth_settings` and the two `users` columns stay in this release and are dropped in a later one. The
previous images therefore run on the new schema with the settings from the update moment. Links made after the update
are unknown to them and are made again by email. `tools/rollback-drill.sh` proves this. A full data rollback is a restore.

## 7. Identity mapping rules

In this order, all checks before any change. The domain rule of section 5 comes first and applies to every case; the
24-hour permission does not lift it.

1. Known (`authority_key`, `subject_id`): that user signs in. Name and email follow the directory; role and
   organization do not change.
2. No known identity, email belongs to an existing user: link only when all hold:
   - the user has no external identity yet;
   - this provider is the default of the email domain, or (LDAP only) no provider has the domain; an alternative needs
     the 24-hour permission below;
   - the user is active;
   - the user is not an admin with a local password, unless an admin allowed the link for that user (valid 24 hours).
3. No user with that email: create an employee; an authorised alternative may do this too.
4. Otherwise refuse with the general message, and write the reason to the audit log.

A person who needs a second identity gets it through the same 24-hour permission on the user screen. The screen lists
the linked identities and can remove one.

Generic OIDC uses the email claim only when `email_verified` is true. The admin may switch that off for a provider that
does not send it; the screen explains the risk.

## 8. Behaviour of providers

**LDAP failover.** Servers are tried in order, inside one provider only. The next server is tried on DNS, connect or
timeout errors. It is not tried after a wrong password, a missing user, a certificate error, or a connection lost after
the password was sent. A failed server is skipped for 60 s.

**Connection test.** Enabling needs a passed test of the current `config_version`. Changed settings of an enabled
provider are tested before saving; a failed test changes nothing.

- LDAP: every listed server must pass connect, TLS, bind and base DN.
- Entra: as today.
- Generic OIDC: discovery, matching issuer, signing keys, then a token request with an invalid code. `invalid_client`
  fails the test, `invalid_grant` proves the secret. Any other answer passes with the note "secret not confirmed".

**Sessions of a disabled provider** (owner decision 2026-12-22). Disabling or removing a provider stops new sign-ins at
once; open sessions run until their normal end (idle time or `MaxSessionHours`). The cookie therefore needs no provider
id. The confirm dialog says this and shows how many linked users are affected. Accepted risk: a user of a closed
directory stays signed in until then. To end one user's access at once, deactivate the user; that already ends the
session at the next request.

**Removing** needs a disabled provider and a confirmation. Its identities are deleted; users and their history stay.

**Last admin.** Disabling Local, and disabling or removing any provider, needs at least one active admin with a local
password. While Local is disabled, that admin cannot be deactivated or demoted either.

**Account link** (owner decision 2026-12-22): the strict automatic rule of section 7.

## 9. Security

| Topic | Rule |
| --- | --- |
| Secrets | Data Protection; the API returns only "set / not set"; never in audit or logs |
| SSRF | HTTPS; no redirects; connect-time address check shared with `SmtpTargetPolicy` (metadata and link-local refused, private networks allowed for an internal Keycloak); loopback refused outside Development. LDAP hosts get the same address check |
| Open redirect | After sign-in always `/`; no return URL from the client |
| Redirect URI | Always from `App:PublicBaseUrl` |
| Issuer | Discovery issuer must match the configured authority; Entra accepts one tenant id, not `common` |
| Brute force | Per-IP limits stay, also on `/auth/route`. LDAP lock per provider and name, and per provider and account; the key is hashed, so its column does not change |
| Error texts | One general sign-in error; "directory unreachable" stays separate and never names a user |
| Audit | Create, change (field names only), test, enable, disable, remove, link, unlink, refused link, domain mapping and default changes, sign-in with provider |

## 10. API

Admin, under `/api/v1/admin/auth-providers`: `GET /`, `GET /{id}`, `POST /ldap`, `POST /entra`, `POST /oidc`,
`PUT /{id}/ldap|entra|oidc`, `PUT /{id}/domains`, `PUT /order`, `POST /{id}/test`, `GET /{id}/impact`, `POST /{id}/enable`,
`POST /{id}/disable`, `DELETE /{id}`. Users: `GET /admin/users/{id}/identities`,
`DELETE /admin/users/{id}/identities/{identityId}`, `POST /admin/users/{id}/allow-identity-link`.

Sign-in: `GET /auth/providers` (names, types, ids of enabled providers), `POST /auth/route`,
`GET /auth/oidc/{providerId}/start`, `POST /auth/login/ldap` with `providerId`, `POST /auth/login` as today.

Removed: `/admin/auth-settings*`, `/auth/method`, `/auth/oidc/start`. Only our own frontend uses them. The old callback path stays.

## 11. Frontend

- "Giriş Yöntemi" becomes "Kimlik Sağlayıcıları": a `DataList` with name, type, domains, status, last test, last update
  and actions; empty, loading and error states from `src/shared/feedback`.
- Add and edit pages for LDAP, Entra and generic OIDC with the bound fields of `src/shared/form`. The redirect URI is
  shown with a copy button. Secrets show only that a value is stored.
- The domain editor shows for each domain the default and the alternatives, and asks for the MFA confirmation before
  an alternative is authorised.
- The login page becomes identifier-first when more than one provider is usable. It names the authorised alternatives.
- The user screen gets a "Bağlı kimlikler" section.
- Turkish texts in `locales/tr`; components come from Astryx.

## 12. Affected files

- **Domain:** new `Auth/AuthProvider*.cs`, `Users/ExternalIdentity.cs`; changed `Users/User.cs`, `ErrorCodes`,
  `AuditActions`, `AuditEntityTypes`, `SerializationLocks`; `AuthSettings.cs` stays only for the kept table.
- **Application:** new `Features/Auth/Providers/*`, `Features/Auth/SignInRouting.cs`, `Features/Users/*Identit*.cs`;
  changed `Login`, `GetMe`, everything in `Features/Auth/Directory/`, `CreateUser`,
  `UpdateUser`, `SetUserActive`, `LastAdminGuard`, `DispatchOutbox`, `ILdapDirectory`, `ILoginProviderCache`;
  removed `Features/Auth/Settings/*`.
- **Infrastructure:** two migrations, new configurations, `AppDbContext`, `NovellLdapDirectory`, `LdapSignInThrottle`,
  a tester for generic OIDC next to `EntraConnectionTester`, the shared outbound address policy.
- **Api:** `EntraAuthentication.cs` becomes `OidcAuthentication.cs`; new scheme provider; `AuthEndpoints`,
  `AuthSettingsEndpoints` (becomes `AuthProviderEndpoints`), `ApiRoutes`.
- **Frontend:** `features/auth/*`, `features/admin/auth/*`, `features/admin/users/*`, `adminRouter.tsx`,
  `shared/routes.ts`, `shared/navigation/routeMeta.ts`, `locales/tr/*.json`, generated OpenAPI JSON and `schema.d.ts`.
- **Tests and tools:** all tests in `Auth/`, `UsersPage.test.tsx`, `frontend/e2e/`, `tools/directory-contract-test.sh`,
  `deploy/test-directory/`.

## 13. Work packages

Each package ends with its own tests, `tools/lint.sh` and a review. The old path works until package 6.

| # | Package | Done when |
| --- | --- | --- |
| 1 | Domain model, tables, both migrations | A database at the previous schema with Entra, LDAP and Local data migrates; secrets decrypt; user ids, roles and links are equal before and after |
| 2 | External identities and link rules | Tests for every rule in section 7, including the takeover attempts |
| 3 | LDAP: servers, attributes, failover, throttle per provider | Three independent directories; failover on connection errors only; a wrong password reaches exactly one server |
| 4 | OIDC: scheme provider, options, generic mapper, address policy | Two Entra tenants and two generic providers together; wrong issuer refused; a broken provider does not affect other requests |
| 5 | Provider administration: test, enable, disable, remove, guards, audit | Untested settings cannot be enabled; a failed edit leaves the live settings working; changes apply without restart |
| 6 | Routing, Local rules; removal of the old endpoints | Domain, default, alternative and unknown-name tests; a disabled provider refuses new sign-ins while an open session continues; emergency admin signs in |
| 7 | Admin screens, login page, user identities | Frontend tests, contract types regenerated |
| 8 | E2E, contract tests, rollback drill, `tools/ui-qa.sh`, full `tools/build.sh`, ADR-0063, README and technical docs | All green; anything not run is listed |

## 14. Test plan

| Scenario from the brief | Level |
| --- | --- |
| Single LDAP, three LDAPs, LDAP with SSO | API integration with the fake directory; Docker contract test |
| Several servers of one domain, failover, unreachable, invalid certificate | Infrastructure tests against local sockets; Docker contract test |
| Two Entra tenants, several generic OIDC, invalid issuer | API integration with a local token issuer; Docker contract test |
| Routing, two defaults for one domain, authorised and unauthorised alternatives, same user name in two domains, wrong password | API integration |
| Disabled provider, live configuration change | API integration in one running host, no restart |
| Emergency admin, last-admin guard | API integration and E2E |
| Migration, preserved permissions | Migration test from the previous schema; rollback drill |
| Identifier-first login, provider screens | Vitest and Playwright |

Security tests are first shown to fail without their guard.

Cannot be tested here: a real Entra tenant, a real Active Directory, Google Workspace and Okta. They need accounts from
the owner. Until then the documents say "standard OIDC, tested with a mock server".

## 15. Success criteria

- Several LDAP and OIDC providers sign users in at the same time in one installation.
- Adding, changing or disabling one needs only the admin panel.
- An existing installation works after the update without touching its LDAP or SSO settings.
- No new service, container, package or licence.
