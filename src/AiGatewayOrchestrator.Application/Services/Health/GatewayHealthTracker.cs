using System.Globalization;
using AiGatewayOrchestrator.Application.Configuration;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Application.Services.Health;

/// <summary>
/// <see cref="IGatewayHealthTracker"/> over <see cref="IGatewayHealthRepository"/>: each report is
/// read-modify-save under the gateway's lock (<see cref="GatewayHealthLocks"/>), the rules live in
/// <see cref="GatewayHealth"/>. A parked gateway is switched off (<see cref="GatewayConfiguration.Disable"/>)
/// and the model catalog cache is cleared, like any other gateway write.
/// </summary>
public sealed class GatewayHealthTracker(
    IGatewayHealthRepository repository,
    IGatewayConfigurationRepository configurationRepository,
    IModelCatalogCache modelCatalogCache,
    IRelayEventRecorder eventRecorder,
    GatewayHealthLocks locks,
    IOptions<GatewayHealthOptions> options,
    TimeProvider timeProvider,
    ILogger<GatewayHealthTracker> logger) : IGatewayHealthTracker
{
    private readonly GatewayHealthPolicy _policy = options.Value.ToPolicy();

    public int MaxTrips => _policy.Cooldowns.Count;

    public async Task<GatewayHealthBoard> GetBoardAsync(CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        try
        {
            return new GatewayHealthBoard(await repository.GetAllAsync(cancellationToken), now);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Reading gateway health failed; every gateway is treated as up");
            return GatewayHealthBoard.Empty(now);
        }
    }

    public Task ReportSuccessAsync(GatewayConfiguration gateway, RelayCallContext call, CancellationToken cancellationToken = default) =>
        ReportAsync(gateway, call, (health, now) => health.RecordSuccess(now, _policy), cancellationToken);

    public Task ReportFailureAsync(
        GatewayConfiguration gateway,
        string reason,
        int? statusCode,
        RelayCallContext call,
        CancellationToken cancellationToken = default) =>
        ReportAsync(gateway, call, (health, now) => health.RecordFailure(now, reason, statusCode, _policy), cancellationToken);

    public async Task ResetAsync(Guid gatewayId, CancellationToken cancellationToken = default)
    {
        using var held = await locks.AcquireAsync(gatewayId, cancellationToken);
        await repository.DeleteAsync(gatewayId, cancellationToken);
    }

    // Health is bookkeeping: a failing store is logged and never changes what the caller does.
    private async Task ReportAsync(
        GatewayConfiguration gateway,
        RelayCallContext call,
        Func<GatewayHealth, DateTimeOffset, GatewayHealthUpdate> report,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(gateway);
        ArgumentNullException.ThrowIfNull(call);
        try
        {
            var applied = await ApplyLockedAsync(gateway.Id, report, cancellationToken);
            await ActOnChangesAsync(gateway, applied, call, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Recording the health of gateway {GatewayName} failed; routing is unaffected", gateway.Name);
        }
    }

    private async Task<AppliedReport> ApplyLockedAsync(
        Guid gatewayId,
        Func<GatewayHealth, DateTimeOffset, GatewayHealthUpdate> report,
        CancellationToken cancellationToken)
    {
        using var held = await locks.AcquireAsync(gatewayId, cancellationToken);
        var before = await repository.GetAsync(gatewayId, cancellationToken);
        var update = report(before, timeProvider.GetUtcNow());
        await repository.SaveAsync(update.Health, cancellationToken);
        return new AppliedReport(before, update);
    }

    private async Task ActOnChangesAsync(GatewayConfiguration gateway, AppliedReport report, RelayCallContext call, CancellationToken cancellationToken)
    {
        foreach (var change in report.Update.Changes)
            await ActOnChangeAsync(gateway, change, report, call, cancellationToken);
    }

    private Task ActOnChangeAsync(
        GatewayConfiguration gateway,
        GatewayHealthChange change,
        AppliedReport report,
        RelayCallContext call,
        CancellationToken cancellationToken) => change switch
    {
        GatewayHealthChange.WentDown => Announce(gateway, call, RelayEventKinds.GatewayDown, DescribeDown(report), LogLevel.Warning),
        GatewayHealthChange.CameUp => Announce(gateway, call, RelayEventKinds.GatewayUp, "First success after being marked down.", LogLevel.Information),
        GatewayHealthChange.NewSession => Announce(gateway, call, RelayEventKinds.NewSession, DescribeNewSession(report.Update.Health), LogLevel.Information),
        GatewayHealthChange.Parked => ParkAsync(gateway, call, cancellationToken),
        _ => Task.CompletedTask,
    };

    private Task Announce(GatewayConfiguration gateway, RelayCallContext call, string kind, string detail, LogLevel level)
    {
        logger.Log(level, "Gateway {GatewayName}: {HealthEvent} ({Detail})", gateway.Name, kind, detail);
        eventRecorder.Record(call, RelayEventDraft.About(kind, gateway) with { Detail = detail });
        return Task.CompletedTask;
    }

    private async Task ParkAsync(GatewayConfiguration gateway, RelayCallContext call, CancellationToken cancellationToken)
    {
        await SwitchOffAsync(gateway.Id, cancellationToken);
        await Announce(gateway, call, RelayEventKinds.GatewayParked, $"Marked down {MaxTrips} times; switched off until you turn it on again.", LogLevel.Warning);
    }

    // Reloaded so a concurrent edit of the gateway is not overwritten with the relay's snapshot.
    private async Task SwitchOffAsync(Guid gatewayId, CancellationToken cancellationToken)
    {
        var current = await configurationRepository.GetByIdAsync(gatewayId, cancellationToken);
        if (current is null)
            return;

        current.Disable();
        await configurationRepository.UpdateAsync(current, cancellationToken);
        modelCatalogCache.Invalidate();
    }

    private string DescribeDown(AppliedReport report)
    {
        var health = report.Update.Health;
        var until = health.DownUntil?.ToUniversalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        var failures = report.Before.ConsecutiveFailures + 1;
        return $"Marked down until {until} UTC (trip {health.TripCount} of {MaxTrips}) after {failures} consecutive failure{(failures == 1 ? "" : "s")}: {health.LastFailureReason}";
    }

    private string DescribeNewSession(GatewayHealth health) =>
        $"{_policy.NewSessionAfter502} consecutive HTTP 502 answers; the next requests use a new upstream session (generation {health.SessionGeneration}).";

    private sealed record AppliedReport(GatewayHealth Before, GatewayHealthUpdate Update);
}
