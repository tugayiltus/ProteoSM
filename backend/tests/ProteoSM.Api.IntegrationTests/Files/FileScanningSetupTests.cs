using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;
using ProteoSM.Application.Abstractions;
using ProteoSM.Infrastructure;
using ProteoSM.Infrastructure.Files;

namespace ProteoSM.Api.IntegrationTests.Files;

/// <summary>FileScanning:Mode picks the scanner and must be set outside Development (ADR-0061).</summary>
public sealed class FileScanningSetupTests
{
    private const string ModeKey = "FileScanning:Mode";
    private const string HostKey = "FileScanning:ClamAv:Host";
    private const string PortKey = "FileScanning:ClamAv:Port";
    private const string TimeoutKey = "FileScanning:ClamAv:TimeoutSeconds";

    [Fact]
    public void Missing_mode_fails_outside_development()
    {
        using var provider = Build(Environments.Production, []);

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<FileScanningOptions>>().Value);
    }

    [Fact]
    public void ClamAv_mode_without_a_host_fails()
    {
        using var provider = Build(Environments.Production, new() { [ModeKey] = nameof(FileScanMode.ClamAv) });

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<FileScanningOptions>>().Value);
    }

    [Theory]
    [InlineData("PortKey", "0")]
    [InlineData("TimeoutKey", "0")]
    public void ClamAv_mode_with_a_bad_port_or_timeout_fails(string setting, string value)
    {
        var key = setting == "PortKey" ? PortKey : TimeoutKey;
        using var provider = Build(Environments.Production, new() { [ModeKey] = nameof(FileScanMode.ClamAv), [HostKey] = "clamav", [key] = value });

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<FileScanningOptions>>().Value);
    }

    [Theory]
    [InlineData(null, typeof(NoFileScanner))]
    [InlineData(nameof(FileScanMode.None), typeof(NoFileScanner))]
    [InlineData(nameof(FileScanMode.ClamAv), typeof(ClamAvFileScanner))]
    public void Mode_picks_the_scanner_in_development(string? mode, Type expected)
    {
        var settings = new Dictionary<string, string?> { [HostKey] = "clamav" };
        if (mode is not null)
        {
            settings[ModeKey] = mode;
        }

        using var provider = Build(Environments.Development, settings);

        Assert.IsType(expected, provider.GetRequiredService<IFileScanner>());
    }

    private static ServiceProvider Build(string environment, Dictionary<string, string?> settings)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = environment });
        services.AddInfrastructure();
        return services.BuildServiceProvider();
    }
}
