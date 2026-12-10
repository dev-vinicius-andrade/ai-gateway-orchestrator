using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Services.Sessions;
using AiGatewayOrchestrator.Domain.Records;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AiGatewayOrchestrator.Infrastructure.Sessions;

/// <summary>
/// Drains <see cref="RelayEventChannel"/> into the event store in batches, each in its own DI
/// scope. A failing batch is logged and dropped: the timeline is best effort and never slows the
/// relay down. On shutdown what is still queued gets one last write.
/// </summary>
internal sealed class RelayEventWriterService(
    RelayEventChannel channel,
    IServiceScopeFactory scopeFactory,
    ILogger<RelayEventWriterService> logger) : BackgroundService
{
    internal const int MaxBatchSize = 200;

    private static readonly TimeSpan FinalFlushTimeout = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await DrainUntilStoppedAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down: the final flush below writes what is still queued.
        }

        await FlushRemainingAsync();
    }

    private async Task DrainUntilStoppedAsync(CancellationToken stoppingToken)
    {
        while (await channel.Reader.WaitToReadAsync(stoppingToken))
            await WriteBatchAsync(ReadBatch(), stoppingToken);
    }

    private async Task FlushRemainingAsync()
    {
        using var timeout = new CancellationTokenSource(FinalFlushTimeout);
        for (var batch = ReadBatch(); batch.Count > 0; batch = ReadBatch())
            await WriteBatchAsync(batch, timeout.Token);
    }

    private List<RelayEvent> ReadBatch()
    {
        var batch = new List<RelayEvent>();
        while (batch.Count < MaxBatchSize && channel.Reader.TryRead(out var relayEvent))
            batch.Add(relayEvent);

        return batch;
    }

    private async Task WriteBatchAsync(IReadOnlyList<RelayEvent> batch, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<IRelayEventStore>();
            await store.AddRangeAsync(batch, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Writing {EventCount} session events failed; they are dropped", batch.Count);
        }
    }
}
