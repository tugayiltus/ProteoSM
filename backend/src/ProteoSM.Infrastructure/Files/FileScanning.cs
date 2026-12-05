using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;

namespace ProteoSM.Infrastructure.Files;

public enum FileScanMode
{
    None,
    ClamAv,
}

/// <summary>Malware scanning of uploaded files (ADR-0061).</summary>
public sealed class FileScanningOptions
{
    public const string SectionName = "FileScanning";

    /// <summary>
    /// <see cref="FileScanMode.None"/> or <see cref="FileScanMode.ClamAv"/>. Required outside Development, so an install
    /// chooses "no scanning" on purpose.
    /// </summary>
    public FileScanMode? Mode { get; set; }

    public ClamAvOptions ClamAv { get; set; } = new();
}

public sealed class ClamAvOptions
{
    public const int DefaultPort = 3310;
    public const int DefaultTimeoutSeconds = 30;

    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = DefaultPort;

    public int TimeoutSeconds { get; set; } = DefaultTimeoutSeconds;
}

/// <summary>No scanner: every file that passed the type and size checks is clean.</summary>
public sealed class NoFileScanner : IFileScanner
{
    public Task<bool> IsCleanAsync(string storageKey, CancellationToken cancellationToken) => Task.FromResult(true);

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => Task.FromResult(true);
}

/// <summary>
/// Streams a stored file to a <c>clamd</c> daemon with the <c>INSTREAM</c> command (ADR-0061). Any answer other than a
/// clean or a found verdict, and any connection failure or timeout, throws <see cref="FileScanUnavailableException"/>.
/// </summary>
public sealed class ClamAvFileScanner(IFileStore files, IOptions<FileScanningOptions> options, ILogger<ClamAvFileScanner> logger) : IFileScanner
{
    /// <summary>clamd reads at most this many bytes per chunk by default; any size up to it is accepted.</summary>
    public const int ChunkBytes = 64 * 1024;

    private const int LengthPrefixBytes = 4;
    private const byte Terminator = 0;
    private const string CleanReply = "stream: OK";
    private const string FoundSuffix = " FOUND";
    private const string PongReply = "PONG";
    private const int ReplyBufferBytes = 256;

    // The "z" prefix makes clamd read the command and write its reply terminated by a zero byte.
    private static readonly byte[] InStreamCommand = "zINSTREAM\0"u8.ToArray();
    private static readonly byte[] PingCommand = "zPING\0"u8.ToArray();

    private readonly ClamAvOptions settings = options.Value.ClamAv;

    public async Task<bool> IsCleanAsync(string storageKey, CancellationToken cancellationToken)
    {
        await using var file = files.OpenRead(storageKey)
            ?? throw new InvalidOperationException($"Stored file {storageKey} is missing before its scan.");
        var reply = await ExchangeAsync(async (stream, ct) =>
        {
            await stream.WriteAsync(InStreamCommand, ct);
            var buffer = new byte[LengthPrefixBytes + ChunkBytes];
            int read;
            while ((read = await file.ReadAsync(buffer.AsMemory(LengthPrefixBytes, ChunkBytes), ct)) > 0)
            {
                BinaryPrimitives.WriteUInt32BigEndian(buffer, (uint)read);
                await stream.WriteAsync(buffer.AsMemory(0, LengthPrefixBytes + read), ct);
            }

            BinaryPrimitives.WriteUInt32BigEndian(buffer, 0);
            await stream.WriteAsync(buffer.AsMemory(0, LengthPrefixBytes), ct);
        }, cancellationToken);

        if (reply == CleanReply)
        {
            return true;
        }

        if (reply.EndsWith(FoundSuffix, StringComparison.Ordinal))
        {
            logger.LogWarning("ClamAV rejected stored file {StorageKey}: {Verdict}", storageKey, reply);
            return false;
        }

        logger.LogError("ClamAV gave no verdict for stored file {StorageKey}: {Reply}", storageKey, reply);
        throw new FileScanUnavailableException();
    }

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await ExchangeAsync((stream, ct) => stream.WriteAsync(PingCommand, ct).AsTask(), cancellationToken) == PongReply;
        }
        catch (FileScanUnavailableException)
        {
            // ExchangeAsync has logged the cause.
            return false;
        }
    }

    private async Task<string> ExchangeAsync(Func<NetworkStream, CancellationToken, Task> send, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(settings.Host, settings.Port, timeout.Token);
            await using var stream = client.GetStream();
            await send(stream, timeout.Token);
            return await ReadReplyAsync(stream, timeout.Token);
        }
        catch (Exception exception) when (exception is SocketException or IOException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogError(exception, "ClamAV at {Host}:{Port} did not answer", settings.Host, settings.Port);
            throw new FileScanUnavailableException(exception);
        }
    }

    private static async Task<string> ReadReplyAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var reply = new MemoryStream();
        var buffer = new byte[ReplyBufferBytes];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            var end = Array.IndexOf(buffer, Terminator, 0, read);
            reply.Write(buffer, 0, end < 0 ? read : end);
            if (end >= 0)
            {
                break;
            }
        }

        return Encoding.ASCII.GetString(reply.ToArray()).Trim();
    }
}
