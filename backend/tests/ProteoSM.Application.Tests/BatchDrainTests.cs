using ProteoSM.Application.Notifications;

namespace ProteoSM.Application.Tests;

public sealed class BatchDrainTests
{
    private const int Batch = 50;
    private const int MaxBatches = 4;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A queue of <paramref name="backlog"/> rows that each batch takes up to <see cref="Batch"/> rows from.</summary>
    private static (Func<CancellationToken, Task<int>> RunBatch, Func<int> Calls) Queue(int backlog)
    {
        var left = backlog;
        var calls = 0;
        return (_ =>
        {
            calls++;
            var taken = Math.Min(Batch, left);
            left -= taken;
            return Task.FromResult(taken);
        }, () => calls);
    }

    [Fact]
    public async Task A_full_batch_runs_the_next_one_at_once_until_a_batch_comes_back_short()
    {
        var (runBatch, calls) = Queue(120);

        var total = await BatchDrain.RunAsync(runBatch, Batch, MaxBatches, Ct);

        Assert.Equal(120, total);
        Assert.Equal(3, calls());
    }

    [Fact]
    public async Task A_large_backlog_stops_after_the_batch_limit_and_waits_for_the_next_run()
    {
        var (runBatch, calls) = Queue(1000);

        var total = await BatchDrain.RunAsync(runBatch, Batch, MaxBatches, Ct);

        Assert.Equal(Batch * MaxBatches, total);
        Assert.Equal(MaxBatches, calls());
    }

    [Fact]
    public async Task An_empty_queue_runs_one_batch_only()
    {
        var (runBatch, calls) = Queue(0);

        Assert.Equal(0, await BatchDrain.RunAsync(runBatch, Batch, MaxBatches, Ct));
        Assert.Equal(1, calls());
    }
}
