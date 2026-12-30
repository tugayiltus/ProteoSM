namespace ProteoSM.Api.Contracts;

public sealed record CsrfTokenResponse(string Token);

public sealed record LoginRequest(string Email, string Password);

public sealed record LdapLoginRequest(Guid ProviderId, string Identifier, string Password);

public sealed record LoginResponse(bool MustChangePassword);

public sealed record ForgotPasswordRequest(string Email);

public sealed record SetPasswordRequest(string Token, string NewPassword);
