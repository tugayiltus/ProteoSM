namespace ProteoSM.Application.Notifications;

/// <summary>
/// Runs batches of a worker job back to back while each batch comes back full, so a mail backlog drains in one
/// job run instead of one batch per interval. The batch limit keeps one run short; the next run continues.
/// </summary>
public static class BatchDrain
{
    /// <summary>Most batches in one job run of the mail jobs: with 50 rows a batch, 500 rows per run.</summary>
    public const int MaxBatchesPerRun = 10;

    public static async Task<int> RunAsync(Func<CancellationToken, Task<int>> runBatch, int batch, int maxBatches, CancellationToken cancellationToken)
    {
        var total = 0;
        for (var round = 0; round < maxBatches; round++)
        {
            var processed = await runBatch(cancellationToken);
            total += processed;
            if (processed < batch)
            {
                break;
            }
        }

        return total;
    }
}
