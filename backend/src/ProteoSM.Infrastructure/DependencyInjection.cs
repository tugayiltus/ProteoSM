using System.Net;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ProteoSM.Application.Abstractions;
using ProteoSM.Infrastructure.Email;
using ProteoSM.Infrastructure.Files;
using ProteoSM.Infrastructure.Persistence;
using ProteoSM.Infrastructure.Reports;
using ProteoSM.Infrastructure.Security;

namespace ProteoSM.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "Default";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        // The connection string is read when the first DbContext is created, so hosts that never
        // touch the database (OpenAPI generation) start without one.
        services.AddDbContext<AppDbContext>((provider, options) =>
        {
            var connectionString = provider.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionStringName)
                ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is not configured. Run tools/db-up.sh.");
            options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention();
        });
        services.AddScoped<IAppDbContext>(provider => provider.GetRequiredService<AppDbContext>());
        services.AddScoped<ITicketNumberGenerator, TicketNumberGenerator>();
        services.AddScoped<IAssetTagGenerator, AssetTagGenerator>();
        services.AddScoped<IOutboxClaimer, OutboxClaimer>();
        services.AddScoped<IEmailDeliveryClaimer, EmailDeliveryClaimer>();
        services.AddScoped<IExportJobClaimer, ExportJobClaimer>();
        services.AddSingleton<IPasswordService, PasswordService>();
        services.AddOptions<FileStorageOptions>().BindConfiguration(FileStorageOptions.SectionName);
        services.AddSingleton<LocalFileStore>();
        services.AddSingleton<IFileStore>(provider => provider.GetRequiredService<LocalFileStore>());
        AddFileScanning(services);
        services.AddScoped<IReportFileWriter, ExcelReportWriter>();

        // Account-link tokens (ADR-0015, ADR-0017); the key ring is shared by the API and the Worker (ADR-0024).
        services.AddOptions<KeyStorageOptions>().BindConfiguration(KeyStorageOptions.SectionName);
        services.AddProteoSMDataProtection();
        services.AddSingleton<IAccountLinkProtector, AccountLinkProtector>();
        services.AddSingleton<IAuthSecretProtector, AuthSecretProtector>();
        services.AddSingleton<IMonitoringSecretProtector, MonitoringSecretProtector>();
        services.AddSingleton<ILicenceKeyProtector, LicenceKeyProtector>();
        services.AddSingleton<IEmailSecretProtector, EmailSecretProtector>();
        services.AddSingleton<Identity.LdapServerSelector>();
        services.AddSingleton<ILdapDirectory, Identity.NovellLdapDirectory>();
        // The Worker composes this too, so it lives here, not in ProteoSM.Api.
        services.AddSingleton(provider => Net.OidcBackchannel.Create(allowLoopback: provider.GetRequiredService<IHostEnvironment>().IsDevelopment()));
        services.AddSingleton<IEntraConnectionTester>(provider => new Identity.EntraConnectionTester(provider.GetRequiredService<Net.OidcBackchannel>().Entra));
        services.AddSingleton<IOidcConnectionTester, Identity.OidcConnectionTester>();
        services.AddScoped<ILdapSignInThrottle, LdapSignInThrottle>();

        // Email:Mode picks the transport (spec §3.5); resolving IEmailSender with a missing/unrecognized Mode
        // throws immediately ("fail fast when missing"). ProteoSM.Worker additionally marks EmailOptions
        // ValidateOnStart so a bad Mode fails the host at startup, not at the first send.
        services.AddOptions<EmailOptions>().BindConfiguration(EmailOptions.SectionName);
        services.AddSingleton<IEmailEnvironment, EmailEnvironment>();
        services.AddScoped<IEmailTestSender, MailKitEmailTestSender>();
        services.AddScoped<IInboundMailbox, ImapInboundMailbox>();
        // One cache of the active panel settings for the whole process; only Email:Mode=Smtp ever resolves it.
        services.AddSingleton<ActiveSmtpEndpointProvider>();
        services.AddScoped(CreateEmailSender);
        return services;
    }

    /// <summary>The <see cref="IEmailSender"/> for <c>Email:Mode</c>; Pickup ignores the panel settings and every SMTP value.</summary>
    internal static IEmailSender CreateEmailSender(IServiceProvider provider)
    {
        var mode = provider.GetRequiredService<IOptionsMonitor<EmailOptions>>().CurrentValue.Mode;
        return mode switch
        {
            EmailModes.Smtp => ActivatorUtilities.CreateInstance<SmtpEmailSender>(provider),
            EmailModes.Pickup => ActivatorUtilities.CreateInstance<PickupFolderEmailSender>(provider),
            _ => throw new InvalidOperationException(
                $"Email:Mode '{mode}' is not supported; expected '{EmailModes.Smtp}' or '{EmailModes.Pickup}'."),
        };
    }

    /// <summary>
    /// FileScanning:Mode picks the scanner (ADR-0061). Outside Development a missing mode fails the host at startup,
    /// like a missing Files:RootPath; so does ClamAv without a host, a valid port or a positive timeout.
    /// </summary>
    private static void AddFileScanning(IServiceCollection services)
    {
        services.AddOptions<FileScanningOptions>().BindConfiguration(FileScanningOptions.SectionName)
            .Validate<IHostEnvironment>((options, environment) => options.Mode is not null || environment.IsDevelopment(),
                $"{FileScanningOptions.SectionName}:{nameof(FileScanningOptions.Mode)} must be set outside Development: " +
                $"'{FileScanMode.ClamAv}' to scan uploads, or '{FileScanMode.None}' to accept them unscanned.")
            .Validate(options => options.Mode != FileScanMode.ClamAv || !string.IsNullOrWhiteSpace(options.ClamAv.Host),
                $"{FileScanningOptions.SectionName}:{nameof(FileScanningOptions.ClamAv)}:{nameof(ClamAvOptions.Host)} must be set when the mode is '{FileScanMode.ClamAv}'.")
            .Validate(options => options.Mode != FileScanMode.ClamAv
                    || (options.ClamAv.Port is >= IPEndPoint.MinPort + 1 and <= IPEndPoint.MaxPort && options.ClamAv.TimeoutSeconds > 0),
                $"{FileScanningOptions.SectionName}:{nameof(FileScanningOptions.ClamAv)} needs a port from 1 to {IPEndPoint.MaxPort} and a positive {nameof(ClamAvOptions.TimeoutSeconds)}.")
            .ValidateOnStart();
        services.AddSingleton<NoFileScanner>();
        services.AddSingleton<ClamAvFileScanner>();
        services.AddSingleton<IFileScanner>(provider =>
            provider.GetRequiredService<IOptions<FileScanningOptions>>().Value.Mode == FileScanMode.ClamAv
                ? provider.GetRequiredService<ClamAvFileScanner>()
                : provider.GetRequiredService<NoFileScanner>());
    }
}
