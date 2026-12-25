using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Services.Usage;
using AiGatewayOrchestrator.Domain.Records;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AiGatewayOrchestrator.Infrastructure.Usage;

/// <summary>
/// Adds the usage queued in <see cref="GatewayUsageChannel"/> to the daily totals, one atomic
/// increment at a time, each in its own DI scope. A failing write is logged and that usage is
/// lost: totals are best effort and never slow a call down. A write that started is not
/// cancelled by a shutdown, and what is still queued then gets one last write.
/// </summary>
internal sealed class GatewayUsageWriterService(
    GatewayUsageChannel channel,
    IServiceScopeFactory scopeFactory,
    ILogger<GatewayUsageWriterService> logger) : BackgroundService
{
    private static readonly TimeSpan FinalFlushTimeout = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await WriteUntilStoppedAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down: the final flush below writes what is still queued.
        }

        await FlushRemainingAsync();
    }

    private async Task WriteUntilStoppedAsync(CancellationToken stoppingToken)
    {
        while (true)
        {
            var usage = await channel.Reader.ReadAsync(stoppingToken);
            await WriteAsync(usage, CancellationToken.None);
        }
    }

    private async Task FlushRemainingAsync()
    {
        using var timeout = new CancellationTokenSource(FinalFlushTimeout);
        while (channel.Reader.TryRead(out var usage))
            await WriteAsync(usage, timeout.Token);
    }

    private async Task WriteAsync(GatewayUsage usage, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IGatewayUsageStore>().AddAsync(usage, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Recording token usage of gateway {GatewayName} with model {ModelId} failed; it is missing from the daily totals", usage.GatewayName, usage.ModelId);
        }
    }
}
