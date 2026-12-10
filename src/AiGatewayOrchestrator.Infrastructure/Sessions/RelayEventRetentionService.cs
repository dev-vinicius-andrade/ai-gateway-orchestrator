using AiGatewayOrchestrator.Application.Configuration;
using AiGatewayOrchestrator.Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Sessions;

/// <summary>
/// Deletes session timeline events older than <see cref="SessionsOptions.RetentionDays"/>: once at
/// start, then every <see cref="Interval"/>. A failing run is logged; the next one tries again.
/// </summary>
internal sealed class RelayEventRetentionService(
    IServiceScopeFactory scopeFactory,
    IOptions<SessionsOptions> options,
    TimeProvider timeProvider,
    ILogger<RelayEventRetentionService> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await RunHourlyAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
    }

    private async Task RunHourlyAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, timeProvider);
        await DeleteExpiredAsync(stoppingToken);
        while (await timer.WaitForNextTickAsync(stoppingToken))
            await DeleteExpiredAsync(stoppingToken);
    }

    /// <summary>One retention run; returns how many events were deleted (0 when the run failed).</summary>
    internal async Task<int> DeleteExpiredAsync(CancellationToken cancellationToken)
    {
        var cutoff = timeProvider.GetUtcNow() - options.Value.Retention;
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var deleted = await scope.ServiceProvider.GetRequiredService<IRelayEventStore>().DeleteOlderThanAsync(cutoff, cancellationToken);
            LogDeleted(deleted, cutoff);
            return deleted;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Deleting session events older than {Cutoff} failed; retrying in {Interval}", cutoff, Interval);
            return 0;
        }
    }

    private void LogDeleted(int deleted, DateTimeOffset cutoff)
    {
        if (deleted > 0)
            logger.LogInformation("Deleted {EventCount} session events older than {Cutoff}", deleted, cutoff);
    }
}
