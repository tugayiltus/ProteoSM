import type { components } from '../shared/api/schema';

type AuthProvider = components['schemas']['AuthProviderDto'];

const UPDATED_AT = '2026-12-20T09:00:00Z';

const COMMON = {
  isEnabled: false,
  isTested: false,
  lastTestAt: null,
  lastTestError: null,
  lastSuccessfulTestAt: null,
  updatedAt: UPDATED_AT,
  domains: [],
  ldap: null,
  entra: null,
  oidc: null,
  redirectUri: null,
  version: 7,
};

export const LOCAL_PROVIDER: AuthProvider = { ...COMMON, id: 'p-local', type: 'local', displayName: 'Yerel', isEnabled: true, isTested: true };

export const LDAP_PROVIDER: AuthProvider = {
  ...COMMON,
  id: 'p-ldap',
  type: 'ldap',
  displayName: 'Merkez dizini',
  isTested: true,
  lastTestAt: UPDATED_AT,
  lastSuccessfulTestAt: UPDATED_AT,
  domains: [{ domain: 'sirket.com', isDefault: true }],
  ldap: {
    servers: [{ host: 'dc1.sirket.local', port: 636 }],
    security: 'ldaps',
    baseDn: 'DC=sirket,DC=local',
    bindDn: 'CN=svc,DC=sirket,DC=local',
    hasBindPassword: true,
    userFilter: null,
    usernameAttribute: 'sAMAccountName',
    emailAttribute: 'mail',
    firstNameAttribute: 'givenName',
    lastNameAttribute: 'sn',
    uniqueIdAttribute: 'objectGUID',
    timeoutSeconds: 10,
  },
};

export const ENTRA_PROVIDER: AuthProvider = {
  ...COMMON,
  id: 'p-entra',
  type: 'entra',
  displayName: 'Microsoft',
  entra: { tenantId: '6f1c2b5e-1a2b-4c3d-8e9f-0a1b2c3d4e5f', clientId: 'istemci-1', hasClientSecret: true },
  redirectUri: 'https://itsm.sirket.com/api/v1/auth/oidc/p-entra/callback',
};
