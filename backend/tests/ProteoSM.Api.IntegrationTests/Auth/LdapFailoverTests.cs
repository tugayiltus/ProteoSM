using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using ProteoSM.Application.Abstractions;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Common;
using ProteoSM.Infrastructure.Identity;

namespace ProteoSM.Api.IntegrationTests.Auth;

/// <summary>
/// Which server of a provider is asked, with the real LDAP client against local sockets (ADR-0063). The local TLS server
/// has a certificate no one trusts, so "certificate invalid" also proves that this server was reached.
/// </summary>
public sealed class LdapFailoverTests
{
    private static readonly Guid Provider = Guid.CreateVersion7();
    private static readonly TimeSpan ShortTimeout = TimeSpan.FromSeconds(1);
    private static readonly LdapServerAddress First = new("dc1", 636);
    private static readonly LdapServerAddress Second = new("dc2", 636);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_refused_connection_moves_on_to_the_next_server()
    {
        await using var second = new LocalServer(LocalServer.Tls);

        var match = await Client().FindAsync(Settings([ClosedPort(), second.Address]), "ahmet", Ct);

        Assert.Equal((LdapStatus.CertificateInvalid, 1), (match.Status, second.Connections));
    }

    [Fact]
    public async Task An_unknown_host_moves_on_to_the_next_server()
    {
        await using var second = new LocalServer(LocalServer.Tls);

        var match = await Client().FindAsync(Settings([new LdapServerAddress("yok.invalid", 636), second.Address]), "ahmet", Ct);

        Assert.Equal((LdapStatus.CertificateInvalid, 1), (match.Status, second.Connections));
    }

    [Theory]
    [InlineData(LdapSecurity.Ldaps)]
    [InlineData(LdapSecurity.StartTls)]
    public async Task A_silent_server_moves_on_after_the_time_limit(LdapSecurity security)
    {
        await using var silent = new LocalServer(LocalServer.Silent);
        await using var second = new LocalServer(security == LdapSecurity.Ldaps ? LocalServer.Tls : LocalServer.StartTls);

        var match = await Client().FindAsync(Settings([silent.Address, second.Address]) with { Security = security }, "ahmet", Ct);

        Assert.Equal((LdapStatus.CertificateInvalid, 1, 1), (match.Status, silent.Connections, second.Connections));
    }

    [Theory]
    [InlineData(LdapSecurity.Ldaps)]
    [InlineData(LdapSecurity.StartTls)]
    public async Task An_invalid_certificate_is_refused_and_no_other_server_is_asked(LdapSecurity security)
    {
        await using var first = new LocalServer(security == LdapSecurity.Ldaps ? LocalServer.Tls : LocalServer.StartTls);
        await using var second = new LocalServer(LocalServer.Tls);
        var settings = Settings([first.Address, second.Address]) with { Security = security };

        var match = await Client().FindAsync(settings, "ahmet", Ct);
        var password = await Client().CheckPasswordAsync(settings, "CN=ahmet", "şifre", Ct);

        Assert.Equal((LdapStatus.CertificateInvalid, LdapStatus.CertificateInvalid, 0), (match.Status, password, second.Connections));
    }

    [Fact]
    public async Task Every_server_down_is_unavailable()
    {
        var match = await Client().FindAsync(Settings([ClosedPort(), ClosedPort()]), "ahmet", Ct);

        Assert.Equal(LdapStatus.Unavailable, match.Status);
    }

    [Fact]
    public async Task A_refused_address_is_never_contacted()
    {
        // 0.0.0.0 is on the refused list like the metadata addresses, but reaches this server when nothing refuses it.
        await using var server = new LocalServer(LocalServer.Tls);

        var result = await Client().TestAsync(Settings([server.Address with { Host = "0.0.0.0" }]), Ct);

        Assert.Equal((new LdapTestResult(false, ErrorCodes.AuthDirectoryUnavailable), 0), (result, server.Connections));
    }

    [Fact]
    public async Task The_connection_test_checks_every_server()
    {
        await using var first = new LocalServer(LocalServer.Tls);
        await using var second = new LocalServer(LocalServer.Tls);

        var result = await Client().TestAsync(Settings([first.Address, second.Address]), Ct);

        Assert.Equal(new LdapTestResult(false, ErrorCodes.AuthLdapCertificateInvalid), result);
        Assert.Equal((1, 1), (first.Connections, second.Connections));
    }

    [Fact]
    public async Task A_failed_server_is_asked_last_for_60_seconds()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var selector = new LdapServerSelector(clock);
        var asked = new List<string>();
        Task<bool> FirstIsDown(LdapServerAddress server)
        {
            asked.Add(server.Host);
            return server == First ? throw new LdapServerDownException(server, new IOException()) : Task.FromResult(true);
        }

        await selector.RunAsync(Provider, [First, Second], FirstIsDown);
        await selector.RunAsync(Provider, [First, Second], FirstIsDown);
        clock.Advance(LdapServerSelector.SkipDuration);
        await selector.RunAsync(Provider, [First, Second], FirstIsDown);

        Assert.Equal(["dc1", "dc2", "dc2", "dc1", "dc2"], asked);
    }

    [Fact]
    public async Task A_failed_server_is_still_asked_when_no_other_one_answers()
    {
        var selector = new LdapServerSelector(new FakeTimeProvider(DateTimeOffset.UtcNow));
        await Assert.ThrowsAsync<LdapServerDownException>(() => selector.RunAsync<bool>(Provider, [First], s => throw new LdapServerDownException(s, new IOException())));

        Assert.True(await selector.RunAsync(Provider, [First], _ => Task.FromResult(true)));
    }

    [Fact]
    public async Task An_answer_of_the_directory_never_asks_another_server()
    {
        var asked = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(() => new LdapServerSelector(TimeProvider.System).RunAsync<bool>(Provider, [First, Second], _ =>
        {
            asked++;
            throw new InvalidOperationException("the directory said no");
        }));

        Assert.Equal(1, asked);
    }

    [Fact]
    public void A_typed_name_cannot_change_the_filter()
    {
        const string Typed = @"*)(uid=\";
        const string Escaped = @"\2a\29\28uid=\5c";
        var openLdap = Settings([First]) with { Attributes = new LdapAttributeMap("uid", "mail", "givenName", "sn", "entryUUID"), UserFilter = "(l=Izmir)" };

        Assert.Equal($"(&(objectClass=person)(|(uid={Escaped})(mail={Escaped}))(l=Izmir))", NovellLdapDirectory.UserFilter(openLdap, Typed));
        Assert.Equal(
            $"(&(objectClass=user)(|(sAMAccountName={Escaped})(userPrincipalName={Escaped})(mail={Escaped})))",
            NovellLdapDirectory.UserFilter(Settings([First]), Typed));
    }

    private static NovellLdapDirectory Client() => new(new LdapServerSelector(TimeProvider.System), NullLogger<NovellLdapDirectory>.Instance);

    private static LdapConnectionSettings Settings(IReadOnlyList<LdapServerAddress> servers) =>
        new(Provider, servers, LdapSecurity.Ldaps, "DC=x", "CN=svc", "svc", null, LdapAttributeMap.ActiveDirectory, ShortTimeout);

    private static LdapServerAddress ClosedPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return new LdapServerAddress("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port);
    }

    /// <summary>A loopback listener that counts connections and answers each with one behaviour.</summary>
    private sealed class LocalServer : IAsyncDisposable
    {
        // LDAP extended response with result code success; the message id of the request goes before it.
        private static readonly byte[] ExtendedSuccess = [0x78, 0x07, 0x0a, 0x01, 0x00, 0x04, 0x00, 0x04, 0x00];
        private const byte SequenceTag = 0x30;
        private const int MessageIdStart = 2;
        private const int RequestBufferSize = 256;

        // Made once and before any connection: creating it takes longer than the short time limit of these tests.
        private static readonly X509Certificate2 Certificate = CreateCertificate();

        static LocalServer()
        {
            // An explicit static constructor makes the certificate exist before the first server listens.
        }

        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _loop;
        private int _connections;

        public LocalServer(Func<NetworkStream, CancellationToken, Task> answer)
        {
            _listener.Start();
            Address = new LdapServerAddress("127.0.0.1", ((IPEndPoint)_listener.LocalEndpoint).Port);
            _loop = AcceptAsync(answer);
        }

        public LdapServerAddress Address { get; }

        public int Connections => _connections;

        public static Task Silent(NetworkStream stream, CancellationToken stop) => Task.Delay(System.Threading.Timeout.Infinite, stop);

        public static async Task Tls(NetworkStream stream, CancellationToken stop)
        {
            await using var tls = new SslStream(stream);
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = Certificate }, stop);
            await Task.Delay(System.Threading.Timeout.Infinite, stop);
        }

        public static async Task StartTls(NetworkStream stream, CancellationToken stop)
        {
            var request = new byte[RequestBufferSize];
            await stream.ReadAtLeastAsync(request, 1, cancellationToken: stop);
            var messageId = request.AsSpan(MessageIdStart, MessageIdStart + request[MessageIdStart + 1]);
            byte[] response = [SequenceTag, (byte)(messageId.Length + ExtendedSuccess.Length), .. messageId, .. ExtendedSuccess];
            await stream.WriteAsync(response, stop);
            await Tls(stream, stop);
        }

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            await _loop;
            _listener.Dispose();
            _stop.Dispose();
        }

        private static X509Certificate2 CreateCertificate()
        {
            using var key = RSA.Create(2048);
            using var created = new CertificateRequest("CN=127.0.0.1", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
                .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
            // A certificate with an in-memory key cannot serve TLS on every platform; a PKCS#12 round trip can.
            return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pkcs12), null);
        }

        private async Task AcceptAsync(Func<NetworkStream, CancellationToken, Task> answer)
        {
            var open = new List<Task>();
            try
            {
                while (true)
                {
                    var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                    Interlocked.Increment(ref _connections);
                    open.Add(ServeAsync(client, answer));
                }
            }
            catch (OperationCanceledException)
            {
                await Task.WhenAll(open);
            }
        }

        private async Task ServeAsync(TcpClient client, Func<NetworkStream, CancellationToken, Task> answer)
        {
            using (client)
            {
                try
                {
                    await answer(client.GetStream(), _stop.Token);
                }
                catch (Exception e) when (e is OperationCanceledException or IOException or AuthenticationException)
                {
                    // The client hung up on the untrusted certificate, or the test ended.
                }
            }
        }
    }
}
