using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ProteoSM.Application;
using ProteoSM.Application.Abstractions;
using ProteoSM.Infrastructure;

namespace ProteoSM.Api.IntegrationTests.Worker;

/// <summary>
/// The Worker composes Application and Infrastructure without ProteoSM.Api and validates every handler at start. Ports that
/// the login settings handlers need must therefore come from Infrastructure (ADR-0030).
/// </summary>
public sealed class WorkerServicesTests
{
    [Fact]
    public void Infrastructure_supplies_the_ports_the_login_settings_handlers_need()
    {
        // An empty host, as in the Worker: logging and the host environment, nothing from ProteoSM.Api.
        var services = Host.CreateEmptyApplicationBuilder(null).Services;
        services.AddApplication();
        services.AddInfrastructure();
        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetService<IOidcConnectionTester>());
        Assert.NotNull(provider.GetService<IEntraConnectionTester>());
    }
}
