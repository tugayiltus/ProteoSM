using ProteoSM.Domain.Common;
using ProteoSM.Domain.Email;

namespace ProteoSM.Domain.Tests.Email;

public sealed class InboundMailSettingsTests
{
    private const string Host = "imap.sirket.com";
    private const string UserName = "destek@sirket.com";
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private static InboundMailSettings Configured()
    {
        var settings = InboundMailSettings.CreateDefault(Now);
        settings.Update(Host, InboundMailSettings.ImapsPort, EmailSecurity.SslTls, UserName, "protected-1", "INBOX", Now);
        return settings;
    }

    [Fact]
    public void Default_is_disabled_and_not_configured()
    {
        var settings = InboundMailSettings.CreateDefault(Now);

        Assert.False(settings.IsEnabled);
        Assert.False(settings.IsConfigured);
        Assert.Equal((InboundMailSettings.ImapsPort, EmailSecurity.SslTls, InboundMailSettings.DefaultFolder), (settings.Port, settings.Security, settings.Folder));
    }

    [Fact]
    public void Plain_connection_is_refused()
    {
        var settings = InboundMailSettings.CreateDefault(Now);

        var error = Assert.Throws<DomainException>(() => settings.Update(Host, 143, EmailSecurity.None, UserName, "p", "INBOX", Now));

        Assert.Equal(ErrorCodes.InboundMailPlainText, error.Code);
    }

    [Fact]
    public void Null_password_keeps_the_stored_one_and_blank_folder_is_inbox()
    {
        var settings = Configured();

        settings.Update(Host, InboundMailSettings.ImapsPort, EmailSecurity.SslTls, UserName, null, "  ", Now);

        Assert.Equal("protected-1", settings.PasswordProtected);
        Assert.Equal(InboundMailSettings.DefaultFolder, settings.Folder);
        Assert.True(settings.IsConfigured);
    }

    [Fact]
    public void Enable_needs_a_passing_test_of_the_current_values()
    {
        var settings = Configured();
        var untested = Assert.Throws<DomainException>(() => settings.Enable(Now));
        Assert.Equal(ErrorCodes.InboundMailNotTested, untested.Code);

        settings.RecordTest(true, null, Now);
        settings.Update(Host, InboundMailSettings.ImapsPort, EmailSecurity.SslTls, UserName, null, "Destek", Now);

        Assert.Throws<DomainException>(() => settings.Enable(Now));
        settings.RecordTest(true, null, Now);
        settings.Enable(Now);
        Assert.True(settings.IsEnabled);
    }

    [Fact]
    public void Failed_test_never_stops_a_running_reader()
    {
        var settings = Configured();
        settings.RecordTest(true, null, Now);
        settings.Enable(Now);

        settings.RecordTest(false, ErrorCodes.EmailSettingsAuthFailed, Now);

        Assert.True(settings.IsEnabled);
        Assert.True(settings.IsTested);
        Assert.Equal(ErrorCodes.EmailSettingsAuthFailed, settings.LastTestErrorCode);
        settings.Disable(Now);
        Assert.False(settings.IsEnabled);
    }
}
