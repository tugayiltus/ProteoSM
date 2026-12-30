import { z } from 'zod';

import { ERROR_CODES } from '../../../shared/api/errors';

import type { AuthProvider, EntraProviderInput, LdapProviderInput, OidcProviderInput } from './api';

export const LDAP_SECURITIES = ['ldaps', 'start_tls'] as const;
export const DEFAULT_PORTS = { ldaps: 636, start_tls: 389 } as const;
export const MAX_SERVERS = 5;
const MIN_PORT = 1;
const MAX_PORT = 65535;
const MIN_TIMEOUT_SECONDS = 1;
const MAX_TIMEOUT_SECONDS = 60;
const DEFAULT_TIMEOUT_SECONDS = 10;
const DEFAULT_SCOPES = ['openid', 'profile', 'email'];
const SCOPE_SEPARATOR = ' ';
const WHITESPACE = /\s+/;

const requiredText = z.string().trim().min(1, ERROR_CODES.required);

/** An empty secret keeps the stored one, and an empty optional field clears it; both are null for the API. */
const textOrNull = (value: string) => (value.trim() === '' ? null : value);

export const ldapSchema = z.object({
  displayName: requiredText,
  servers: z.array(z.object({ host: requiredText, port: z.number().int().min(MIN_PORT).max(MAX_PORT) })).min(1).max(MAX_SERVERS),
  security: z.enum(LDAP_SECURITIES),
  baseDn: requiredText,
  bindDn: requiredText,
  bindPassword: z.string(),
  userFilter: z.string(),
  usernameAttribute: requiredText,
  emailAttribute: requiredText,
  firstNameAttribute: requiredText,
  lastNameAttribute: requiredText,
  uniqueIdAttribute: requiredText,
  timeoutSeconds: z.number().int().min(MIN_TIMEOUT_SECONDS).max(MAX_TIMEOUT_SECONDS),
});
export type LdapValues = z.infer<typeof ldapSchema>;

export const entraSchema = z.object({ displayName: requiredText, tenantId: requiredText, clientId: requiredText, clientSecret: z.string() });
export type EntraValues = z.infer<typeof entraSchema>;

export const oidcSchema = z.object({
  displayName: requiredText,
  authority: requiredText,
  discoveryUrl: z.string(),
  clientId: requiredText,
  clientSecret: z.string(),
  scopes: requiredText,
  usernameClaim: requiredText,
  emailClaim: requiredText,
  firstNameClaim: requiredText,
  lastNameClaim: requiredText,
  requireVerifiedEmail: z.boolean(),
});
export type OidcValues = z.infer<typeof oidcSchema>;

export function ldapValues(provider: AuthProvider | null): LdapValues {
  const ldap = provider?.ldap;
  return {
    displayName: provider?.displayName ?? '',
    servers: ldap?.servers.map(({ host, port }) => ({ host, port })) ?? [{ host: '', port: DEFAULT_PORTS.ldaps }],
    security: ldap?.security ?? 'ldaps',
    baseDn: ldap?.baseDn ?? '',
    bindDn: ldap?.bindDn ?? '',
    bindPassword: '',
    userFilter: ldap?.userFilter ?? '',
    usernameAttribute: ldap?.usernameAttribute ?? 'sAMAccountName',
    emailAttribute: ldap?.emailAttribute ?? 'mail',
    firstNameAttribute: ldap?.firstNameAttribute ?? 'givenName',
    lastNameAttribute: ldap?.lastNameAttribute ?? 'sn',
    uniqueIdAttribute: ldap?.uniqueIdAttribute ?? 'objectGUID',
    timeoutSeconds: ldap?.timeoutSeconds ?? DEFAULT_TIMEOUT_SECONDS,
  };
}

export const toLdapInput = (values: LdapValues): LdapProviderInput => ({
  ...values,
  bindPassword: textOrNull(values.bindPassword),
  userFilter: textOrNull(values.userFilter),
});

export const entraValues = (provider: AuthProvider | null): EntraValues => ({
  displayName: provider?.displayName ?? '',
  tenantId: provider?.entra?.tenantId ?? '',
  clientId: provider?.entra?.clientId ?? '',
  clientSecret: '',
});

export const toEntraInput = (values: EntraValues): EntraProviderInput => ({ ...values, clientSecret: textOrNull(values.clientSecret) });

export function oidcValues(provider: AuthProvider | null): OidcValues {
  const oidc = provider?.oidc;
  return {
    displayName: provider?.displayName ?? '',
    authority: oidc?.authority ?? '',
    discoveryUrl: oidc?.discoveryUrl ?? '',
    clientId: oidc?.clientId ?? '',
    clientSecret: '',
    scopes: (oidc?.scopes ?? DEFAULT_SCOPES).join(SCOPE_SEPARATOR),
    usernameClaim: oidc?.usernameClaim ?? 'preferred_username',
    emailClaim: oidc?.emailClaim ?? 'email',
    firstNameClaim: oidc?.firstNameClaim ?? 'given_name',
    lastNameClaim: oidc?.lastNameClaim ?? 'family_name',
    requireVerifiedEmail: oidc?.requireVerifiedEmail ?? true,
  };
}

export const toOidcInput = (values: OidcValues): OidcProviderInput => ({
  ...values,
  discoveryUrl: textOrNull(values.discoveryUrl),
  clientSecret: textOrNull(values.clientSecret),
  scopes: values.scopes.split(WHITESPACE).filter((scope) => scope !== ''),
});
