using Microsoft.Extensions.DependencyInjection;
using ProteoSM.Api.IntegrationTests.Infrastructure;

namespace ProteoSM.Api.IntegrationTests;

[Collection(ApiCollection2.Name)]
public sealed class DependencyInjectionTests(ApiFactory factory)
{
    private const string HandlerSuffix = "Handler";

    [Fact]
    public async Task Every_application_handler_resolves()
    {
        var handlerTypes = typeof(ProteoSM.Application.AssemblyMarker).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false, IsPublic: true } && t.Name.EndsWith(HandlerSuffix, StringComparison.Ordinal))
            .ToList();
        await using var scope = factory.Services.CreateAsyncScope();

        Assert.NotEmpty(handlerTypes);
        Assert.All(handlerTypes, type => Assert.NotNull(scope.ServiceProvider.GetRequiredService(type)));
    }
}
