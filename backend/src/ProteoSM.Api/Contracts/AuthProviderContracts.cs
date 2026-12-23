using ProteoSM.Domain.Auth;

namespace ProteoSM.Api.Contracts;

/// <summary>Body of <c>PUT /admin/auth-providers/{id}/ldap|entra|oidc</c>.</summary>
public sealed record UpdateAuthProviderRequest<TInput>(uint Version, TInput Settings)
    where TInput : class;

/// <summary>Body of <c>PUT /admin/auth-providers/{id}/domains</c>; it replaces the whole list.</summary>
public sealed record SetAuthProviderDomainsRequest(uint Version, IReadOnlyList<ProviderDomainValue> Domains, bool AlternativesConfirmed = false, bool MoveDefaults = false);
