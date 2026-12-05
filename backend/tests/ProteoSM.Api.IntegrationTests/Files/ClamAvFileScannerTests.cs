using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Infrastructure.Files;

namespace ProteoSM.Api.IntegrationTests.Files;

/// <summary>The clamd INSTREAM protocol against a loopback fake daemon (ADR-0061); a real clamd runs only in deploy checks.</summary>
public sealed class ClamAvFileScannerTests
{
    private const string Key = "0123456789abcdef0123456789abcdef";
    private const int TimeoutSeconds = 5;
    private const int LengthPrefixBytes = 4;

    /// <summary>Larger than one chunk, so the test sees more than one length-prefixed chunk.</summary>
    private static readonly byte[] Content = [.. Enumerable.Range(0, ClamAvFileScanner.ChunkBytes + 10).Select(i => (byte)i)];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Clean_verdict_marks_the_file_clean_and_the_daemon_gets_every_byte()
    {
        await using var daemon = FakeClamd.Start("stream: OK");

        var clean = await ScannerFor(daemon.Port).IsCleanAsync(Key, Ct);

        Assert.True(clean);
        Assert.Equal("zINSTREAM", await daemon.CommandAsync);
        Assert.Equal(Content, await daemon.StreamedAsync);
    }

    [Fact]
    public async Task Found_verdict_rejects_the_file()
    {
        await using var daemon = FakeClamd.Start("stream: Eicar-Test-Signature FOUND");

        Assert.False(await ScannerFor(daemon.Port).IsCleanAsync(Key, Ct));
    }

    [Fact]
    public async Task Error_reply_gives_no_verdict()
    {
        await using var daemon = FakeClamd.Start("INSTREAM size limit exceeded. ERROR");

        await Assert.ThrowsAsync<FileScanUnavailableException>(() => ScannerFor(daemon.Port).IsCleanAsync(Key, Ct));
    }

    [Fact]
    public async Task Reply_cut_off_before_its_terminator_gives_no_verdict()
    {
        await using var daemon = FakeClamd.Start("stream: OK", terminate: false);

        await Assert.ThrowsAsync<FileScanUnavailableException>(() => ScannerFor(daemon.Port).IsCleanAsync(Key, Ct));
    }

    [Fact]
    public async Task Health_probes_reuse_the_last_ping_result()
    {
        ClamAvFileScanner scanner;
        await using (var daemon = FakeClamd.Start("PONG"))
        {
            scanner = ScannerFor(daemon.Port);
            Assert.True(await scanner.IsAvailableAsync(Ct));
        }

        // The fake daemon took its one connection and stopped; a second ping would fail.
        Assert.True(await scanner.IsAvailableAsync(Ct));
    }

    [Fact]
    public async Task Closed_port_gives_no_verdict_and_reports_unavailable()
    {
        var scanner = ScannerFor(ClosedPort());

        await Assert.ThrowsAsync<FileScanUnavailableException>(() => scanner.IsCleanAsync(Key, Ct));
        Assert.False(await scanner.IsAvailableAsync(Ct));
    }

    [Fact]
    public async Task Pong_reports_available()
    {
        await using var daemon = FakeClamd.Start("PONG");

        Assert.True(await ScannerFor(daemon.Port).IsAvailableAsync(Ct));
        Assert.Equal("zPING", await daemon.CommandAsync);
    }

    private static ClamAvFileScanner ScannerFor(int port) =>
        new(new OneFileStore(), Options.Create(new FileScanningOptions
        {
            Mode = FileScanMode.ClamAv,
            ClamAv = new ClamAvOptions { Host = IPAddress.Loopback.ToString(), Port = port, TimeoutSeconds = TimeoutSeconds },
        }), NullLogger<ClamAvFileScanner>.Instance);

    private static int ClosedPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private sealed class OneFileStore : IFileStore
    {
        public Stream? OpenRead(string storageKey) => storageKey == Key ? new MemoryStream(Content) : null;

        public Task<string> SaveAsync(ReadOnlyMemory<byte> content, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<string> SaveAsync(Func<Stream, CancellationToken, Task> write, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Delete(string storageKey) => throw new NotSupportedException();
    }

    /// <summary>Accepts one connection, reads a zero-terminated command and, for INSTREAM, the chunks; then sends the reply.</summary>
    private sealed class FakeClamd : IAsyncDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly TaskCompletionSource<string> command = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<byte[]> streamed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Task serving = Task.CompletedTask;

        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

        public Task<string> CommandAsync => command.Task;

        public Task<byte[]> StreamedAsync => streamed.Task;

        public static FakeClamd Start(string reply, bool terminate = true)
        {
            var daemon = new FakeClamd();
            daemon.listener.Start();
            daemon.serving = daemon.ServeAsync(terminate ? reply + "\0" : reply);
            return daemon;
        }

        private async Task ServeAsync(string reply)
        {
            using var client = await listener.AcceptTcpClientAsync(Ct);
            await using var stream = client.GetStream();
            var name = await ReadCommandAsync(stream);
            command.SetResult(name);
            if (name == "zINSTREAM")
            {
                streamed.SetResult(await ReadChunksAsync(stream));
            }

            await stream.WriteAsync(Encoding.ASCII.GetBytes(reply), Ct);
        }

        private static async Task<string> ReadCommandAsync(NetworkStream stream)
        {
            var bytes = new List<byte>();
            var one = new byte[1];
            while (await stream.ReadAsync(one, Ct) == 1 && one[0] != 0)
            {
                bytes.Add(one[0]);
            }

            return Encoding.ASCII.GetString([.. bytes]);
        }

        private static async Task<byte[]> ReadChunksAsync(NetworkStream stream)
        {
            var content = new MemoryStream();
            var prefix = new byte[LengthPrefixBytes];
            while (true)
            {
                await stream.ReadExactlyAsync(prefix, Ct);
                var length = (int)BinaryPrimitives.ReadUInt32BigEndian(prefix);
                if (length == 0)
                {
                    return content.ToArray();
                }

                var chunk = new byte[length];
                await stream.ReadExactlyAsync(chunk, Ct);
                content.Write(chunk);
            }
        }

        public async ValueTask DisposeAsync()
        {
            listener.Stop();
            await serving;
            listener.Dispose();
        }
    }
}
