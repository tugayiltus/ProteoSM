using System.Net;
using System.Net.Sockets;

namespace ProteoSM.Infrastructure.Net;

/// <summary>
/// The HTTP clients for OpenID Connect servers, one for Microsoft Entra and one for servers an admin chose (ADR-0063).
/// Neither follows redirects. The second one speaks HTTPS only and connects only to addresses
/// <see cref="OutboundTargetPolicy"/> allows; it uses no proxy, because behind one the address could not be checked.
/// </summary>
public sealed class OidcBackchannel : IDisposable
{
    /// <summary>A silent server must not hold a sign-in for a minute, which is the default of the handler.</summary>
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ConnectionLifetime = TimeSpan.FromMinutes(5);
    private const long MaxResponseBytes = 1024 * 1024;

    public OidcBackchannel(HttpMessageHandler entra, HttpMessageHandler generic)
    {
        Entra = CreateClient(entra);
        Generic = CreateClient(generic);
    }

    public HttpClient Entra { get; }

    public HttpClient Generic { get; }

    /// <param name="allowLoopback">True in Development only: elsewhere the server's own services are no sign-in provider.</param>
    public static OidcBackchannel Create(bool allowLoopback) =>
        new(new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = ConnectionLifetime },
            new HttpsOnlyHandler(CreateCheckedHandler(address => OutboundTargetPolicy.IsAllowed(address) && (allowLoopback || !IsLoopback(address)))));

    internal static SocketsHttpHandler CreateCheckedHandler(Func<IPAddress, bool> isAllowedTarget) => new()
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        PooledConnectionLifetime = ConnectionLifetime,
        ConnectCallback = async (context, cancellationToken) =>
            new NetworkStream(await OutboundTargetPolicy.ConnectAsync(context.DnsEndPoint.Host, context.DnsEndPoint.Port, isAllowedTarget, cancellationToken), ownsSocket: true),
    };

    public void Dispose()
    {
        Entra.Dispose();
        Generic.Dispose();
    }

    /// <summary>An IPv4 loopback address can also arrive written as IPv6 (<c>::ffff:127.0.0.1</c>).</summary>
    private static bool IsLoopback(IPAddress address) =>
        IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address);

    private static HttpClient CreateClient(HttpMessageHandler handler) =>
        new(handler) { Timeout = RequestTimeout, MaxResponseContentBufferSize = MaxResponseBytes };

    /// <summary>The metadata names the other addresses, so every request is checked, not only the first.</summary>
    private sealed class HttpsOnlyHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            request.RequestUri?.Scheme == Uri.UriSchemeHttps
                ? base.SendAsync(request, cancellationToken)
                : throw new HttpRequestException("An OpenID Connect server is contacted over HTTPS only.");
    }
}
