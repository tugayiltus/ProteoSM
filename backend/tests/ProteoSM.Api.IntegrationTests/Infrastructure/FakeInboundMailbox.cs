using System.Collections.Concurrent;
using ProteoSM.Application.Abstractions;

namespace ProteoSM.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Test double for <see cref="IInboundMailbox"/>: no network in tests. Tests put messages in <see cref="Unseen"/>; a read
/// hands them to the handler in order and moves each one to <see cref="Seen"/> only when the handler returns, like the
/// IMAP mailbox. A failing message stays unseen and the read throws after the others.
/// </summary>
public sealed class FakeInboundMailbox : IInboundMailbox
{
    private static readonly EmailTestResult Passed = new(true, null, null);

    private readonly ConcurrentQueue<ImapConnection> _connections = new();

    public EmailTestResult TestResult { get; set; } = Passed;

    public List<InboundMail> Unseen { get; } = [];

    public List<InboundMail> Seen { get; } = [];

    public IReadOnlyList<ImapConnection> Connections => [.. _connections];

    public Task<EmailTestResult> TestAsync(ImapConnection connection, CancellationToken cancellationToken)
    {
        _connections.Enqueue(connection);
        return Task.FromResult(TestResult);
    }

    public async Task<int> ReadAsync(ImapConnection connection, int maxMessages, Func<InboundMail, CancellationToken, Task> handle, CancellationToken cancellationToken)
    {
        _connections.Enqueue(connection);
        var failed = 0;
        var marked = 0;
        foreach (var mail in Unseen.Take(maxMessages).ToList())
        {
            try
            {
                await handle(mail, cancellationToken);
                Unseen.Remove(mail);
                Seen.Add(mail);
                marked++;
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                failed++;
            }
        }

        return failed == 0 ? marked : throw new InvalidOperationException($"{failed} message(s) failed.");
    }

    public void Reset()
    {
        TestResult = Passed;
        Unseen.Clear();
        Seen.Clear();
        _connections.Clear();
    }
}
