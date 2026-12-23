import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { adminKeys } from '../../../shared/api/adminKeys';
import { api, unwrap } from '../../../shared/api/client';
import type { components } from '../../../shared/api/schema';

export type AuthProvider = components['schemas']['AuthProviderDto'];
export type AuthProviderType = AuthProvider['type'];
export type ProviderDomain = AuthProvider['domains'][number];
export type LdapProviderInput = components['schemas']['LdapProviderInput'];
export type EntraProviderInput = components['schemas']['EntraProviderInput'];
export type OidcProviderInput = components['schemas']['OidcProviderInput'];

/** The settings of one provider kind; the API has one address per kind. */
export type ProviderSettings =
  | { type: 'ldap'; input: LdapProviderInput }
  | { type: 'entra'; input: EntraProviderInput }
  | { type: 'oidc'; input: OidcProviderInput };

/** The local provider is built in: it has no settings, domains or test. */
export const isBuiltIn = (provider: AuthProvider) => provider.type === 'local';

/** A provider opens only after a successful test of its current settings; the server enforces it too. */
export const canEnable = (provider: AuthProvider) => isBuiltIn(provider) || provider.isTested;

const readProviders = () => unwrap(api.GET('/api/v1/admin/auth-providers'));

export function useAuthProviders() {
  return useQuery({ queryKey: adminKeys.authProviders, queryFn: readProviders });
}

/** What opening, closing or removing a provider touches; asked when the confirm dialog opens. */
export function useProviderImpact(id: string) {
  return useQuery({
    queryKey: [...adminKeys.authProviders, id, 'impact'],
    queryFn: () => unwrap(api.GET('/api/v1/admin/auth-providers/{id}/impact', { params: { path: { id } } })),
    gcTime: 0,
  });
}

/** Puts a changed provider into the list at once, so a form that follows its version restarts from the saved values. */
function useProviderSaved() {
  const queryClient = useQueryClient();
  return (saved?: AuthProvider) => {
    if (saved !== undefined) {
      queryClient.setQueryData<AuthProvider[]>(adminKeys.authProviders, (list) =>
        list?.some((item) => item.id === saved.id) === true ? list.map((item) => (item.id === saved.id ? saved : item)) : [...(list ?? []), saved],
      );
    }
    return queryClient.invalidateQueries({ queryKey: adminKeys.authProviders, exact: true });
  };
}

function createProvider(settings: ProviderSettings) {
  switch (settings.type) {
    case 'ldap':
      return unwrap(api.POST('/api/v1/admin/auth-providers/ldap', { body: settings.input }));
    case 'entra':
      return unwrap(api.POST('/api/v1/admin/auth-providers/entra', { body: settings.input }));
    case 'oidc':
      return unwrap(api.POST('/api/v1/admin/auth-providers/oidc', { body: settings.input }));
  }
}

function updateProvider({ id, version }: AuthProvider, settings: ProviderSettings) {
  const params = { path: { id } };
  switch (settings.type) {
    case 'ldap':
      return unwrap(api.PUT('/api/v1/admin/auth-providers/{id}/ldap', { params, body: { version, settings: settings.input } }));
    case 'entra':
      return unwrap(api.PUT('/api/v1/admin/auth-providers/{id}/entra', { params, body: { version, settings: settings.input } }));
    case 'oidc':
      return unwrap(api.PUT('/api/v1/admin/auth-providers/{id}/oidc', { params, body: { version, settings: settings.input } }));
  }
}

/** Creates a provider when `provider` is null, else changes it. */
export function useSaveProvider(provider: AuthProvider | null) {
  const saved = useProviderSaved();
  return useMutation({
    mutationFn: (settings: ProviderSettings) => (provider === null ? createProvider(settings) : updateProvider(provider, settings)),
    onSuccess: (result) => void saved(result),
  });
}

export function useSaveDomains({ id, version }: AuthProvider) {
  const saved = useProviderSaved();
  return useMutation({
    mutationFn: (body: { domains: ProviderDomain[]; alternativesConfirmed: boolean; moveDefaults: boolean }) =>
      unwrap(api.PUT('/api/v1/admin/auth-providers/{id}/domains', { params: { path: { id } }, body: { version, ...body } })),
    onSuccess: (result) => void saved(result),
  });
}

export function useOrderProviders() {
  const saved = useProviderSaved();
  return useMutation({
    mutationFn: (ids: string[]) => unwrap(api.PUT('/api/v1/admin/auth-providers/order', { body: { ids } })),
    onSuccess: () => saved(),
  });
}

/** The test stores its outcome, and with it a new version. */
export function useTestProvider(id: string) {
  const saved = useProviderSaved();
  return useMutation({
    mutationFn: () => unwrap(api.POST('/api/v1/admin/auth-providers/{id}/test', { params: { path: { id } } })),
    onSettled: () => saved(),
  });
}

export function useToggleProvider({ id, version, isEnabled }: AuthProvider) {
  const saved = useProviderSaved();
  return useMutation({
    mutationFn: () => {
      const options = { params: { path: { id } }, body: { version } };
      return isEnabled
        ? unwrap(api.POST('/api/v1/admin/auth-providers/{id}/disable', options))
        : unwrap(api.POST('/api/v1/admin/auth-providers/{id}/enable', options));
    },
    onSuccess: (result) => void saved(result),
  });
}

export function useRemoveProvider({ id, version }: AuthProvider) {
  const saved = useProviderSaved();
  return useMutation({
    mutationFn: () => unwrap(api.DELETE('/api/v1/admin/auth-providers/{id}', { params: { path: { id }, query: { version } } })),
    onSuccess: () => saved(),
  });
}
