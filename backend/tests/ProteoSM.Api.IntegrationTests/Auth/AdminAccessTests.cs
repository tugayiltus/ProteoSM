using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Api.Security;
using ProteoSM.Domain.Users;

namespace ProteoSM.Api.IntegrationTests.Auth;

/// <summary>
/// Every endpoint under <c>api/v1/admin</c> requires the admin policy, so IT staff and employees get 403 on all of them.
/// A new admin endpoint is covered without a change here.
/// </summary>
[Collection(ApiCollection4.Name)]
public sealed partial class AdminAccessTests(ApiFactory factory) : IAsyncLifetime
{
    private const string AdminPrefix = "api/v1/admin";
    private const string AnyMethod = "*";
    private const string TextValue = "x";

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [GeneratedRegex(@"\{(?<name>[^}:?]+)(?<constraint>:[^}?]+)?\??\}")]
    private static partial Regex RouteParameter();

    private IReadOnlyList<RouteEndpoint> AdminEndpoints() =>
        factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.TrimStart('/').StartsWith(AdminPrefix, StringComparison.Ordinal) == true)
            .ToList();

    private static string Describe(RouteEndpoint endpoint) =>
        $"{string.Join(',', endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [AnyMethod])} {endpoint.RoutePattern.RawText}";

    /// <summary>Fills each route parameter with a value its constraint accepts; the record does not need to exist.</summary>
    private static string UrlOf(RouteEndpoint endpoint) =>
        "/" + RouteParameter().Replace(endpoint.RoutePattern.RawText!.TrimStart('/'), match =>
            match.Groups["constraint"].Value.Contains("guid", StringComparison.OrdinalIgnoreCase) ? Guid.NewGuid().ToString() : TextValue);

    [Fact]
    public void Every_admin_endpoint_requires_the_admin_policy()
    {
        var endpoints = AdminEndpoints();
        var open = endpoints
            .Where(e => !e.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.Policy == Policies.Admin))
            .Select(Describe)
            .Order(StringComparer.Ordinal);

        Assert.NotEmpty(endpoints);
        Assert.Equal(string.Empty, string.Join(Environment.NewLine, open));
    }

    [Theory]
    [InlineData(UserRole.ItStaff)]
    [InlineData(UserRole.Employee)]
    public async Task Non_admins_get_forbidden_on_every_admin_endpoint(UserRole role)
    {
        var (client, _) = await ApiClient.LoginAsNewUserAsync(factory, role, $"{role}@example.com");
        var allowed = new List<string>();

        foreach (var endpoint in AdminEndpoints())
        {
            foreach (var method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [HttpMethod.Get.Method])
            {
                var httpMethod = new HttpMethod(method);
                var body = httpMethod == HttpMethod.Get || httpMethod == HttpMethod.Delete ? null : new { };
                using var response = await client.SendAsync(httpMethod, UrlOf(endpoint), body, withCsrf: httpMethod != HttpMethod.Get);
                if (response.StatusCode != HttpStatusCode.Forbidden)
                {
                    allowed.Add($"{method} {endpoint.RoutePattern.RawText} -> {(int)response.StatusCode}");
                }
            }
        }

        // Compared as one text so a failure prints every endpoint that let the caller through.
        Assert.Equal(string.Empty, string.Join(Environment.NewLine, allowed));
    }
}
