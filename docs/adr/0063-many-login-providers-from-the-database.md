# ADR-0063: Many Login Providers at the Same Time, Managed in the Admin Panel

**Date**: 2026-12-23
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

ADR-0030 allows exactly one active login method, one Microsoft Entra tenant and one LDAP server. A company with several directories, an acquired company or a second identity provider cannot use that. The owner asked for any number of LDAP/AD directories and OpenID Connect providers side by side, managed without a code change, redeploy or restart. Design: `docs/superpowers/specs/2026-12-22-dynamic-multi-authentication-design.md`. Commits: `52e305cf`, `ab891099`, `1a68a95b`, `e4bdf92f`, `d8378d35`, `b7ccecea`, `51dce985`, `3dc9f72c`, `59b6b916` (branch `feature/dynamic-multi-authentication`).

## Decision

- **Storage:** one row per provider in `auth_providers` (types `local`, `ldap`, `entra`, `oidc`) with typed settings tables. `external_identities` links a user to an identity by `authority_key` + `subject_id`, so the same id in two directories is two people.
- **OpenID Connect schemes** come from the database through our own scheme provider (`oidc-{providerId}`), only for paths under `/api/v1/auth/oidc/`. A saved change applies without a restart, and one broken provider cannot stop other requests. The migrated Entra provider keeps the old callback path.
- **Routing:** the login page asks for the email first when there is a choice. `POST /auth/route` answers from the email domain only and never reads `users`. A domain has at most one default provider; other providers are alternatives that an admin confirmed. The domain rule is checked at every sign-in on the server. A failed sign-in never falls through to another provider.
- **Account link:** automatic by email only for a user without any external identity, only from the default provider of the domain, and never for an admin with a local password. Every other link needs a permission of an admin, valid for 24 hours.
- **LDAP failover** only between the servers of one provider, and never after a password was sent.
- **Test before use:** a provider can be enabled only after a passed test of its current settings. A stored secret is not reused when the server address changes.
- **Emergency sign-in:** an active admin with a local password always remains; the last one cannot be lost.
- **Disabling a provider** stops new sign-ins; open sessions run to their normal end.
- No plain LDAP, no switch that turns certificate checks off, no new package, service or container.
- `auth_settings`, `users.entra_object_id` and `users.ldap_object_guid` stay for one release, so the previous version still runs on the new schema.

## Alternatives Considered

### Alternative 1: One table with a `jsonb` settings column
- **Pros**: few tables; a new type needs no schema change.
- **Cons**: weak constraints; migration and encryption of fields inside JSON.
- **Why not**: the project keeps rules in the database where it can; the types are few and known.

### Alternative 2: Register schemes in memory with `TryAddScheme`
- **Pros**: the way of the ASP.NET Core sample.
- **Cons**: state in memory that must be loaded at startup and kept in step in every process.
- **Why not**: the database is then no longer the only truth.

### Alternative 3: An identity broker (for example Keycloak) in front of ProteoSM
- **Pros**: SAML, MFA and many providers ready to use.
- **Cons**: another service to install, update, back up and secure.
- **Why not**: too heavy for the small and medium teams the product is for. An existing Keycloak works as an `oidc` provider.

## Consequences

### Positive
- Several directories and identity providers work at once; a single-provider installation keeps its one-step login form.
- An identity cannot cross providers, neither by id nor by email.

### Negative
- Five new tables and more admin screens.
- The migration keeps old columns that a later release must drop.
- `/admin/auth-settings`, `/auth/method` and `/auth/oidc/start` are gone; a browser with the old frontend must reload after the update.

### Risks
- A user of a disabled provider stays signed in until the session ends. Deactivate the user to end access at once.
- An alternative provider may lack the MFA of the default one. ProteoSM cannot see that; the admin confirms a warning, and the confirmation is audited.
- Not tested against a real Entra tenant or a real Active Directory, only against local stand-ins (`tools/directory-contract-test.sh`).
- After a rollback, links made since the update are unknown to the previous version and are made again by email.
