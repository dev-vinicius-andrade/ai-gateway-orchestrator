using System.Globalization;
using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Application.Models;

/// <summary>
/// Every gateway's circuit-breaker state as read at <see cref="Now"/> (one read per routing round).
/// Gateways without a stored row are healthy.
/// </summary>
public sealed class GatewayHealthBoard
{
    private readonly IReadOnlyDictionary<Guid, GatewayHealth> _rows;

    public GatewayHealthBoard(IEnumerable<GatewayHealth> rows, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(rows);
        _rows = rows.ToDictionary(row => row.GatewayId);
        Now = now;
    }

    public DateTimeOffset Now { get; }

    public static GatewayHealthBoard Empty(DateTimeOffset now) => new([], now);

    public GatewayHealth Of(Guid gatewayId) =>
        _rows.TryGetValue(gatewayId, out var health) ? health : GatewayHealth.Healthy(gatewayId);

    public bool IsDown(Guid gatewayId) => Of(gatewayId).IsDownAt(Now);

    /// <summary>The earliest end of a down period among <paramref name="gateways"/>; null when none is down.</summary>
    public DateTimeOffset? EarliestBackAt(IEnumerable<GatewayConfiguration> gateways) =>
        gateways
            .Select(gateway => Of(gateway.Id))
            .Where(health => health.IsDownAt(Now))
            .Select(health => health.DownUntil)
            .Min();

    /// <summary>"marked down until 14:05:00 UTC (trip 2 of 3): HTTP 529", credential-free.</summary>
    public string DescribeDown(Guid gatewayId, int maxTrips)
    {
        var health = Of(gatewayId);
        var until = health.DownUntil?.ToUniversalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture) ?? "?";
        var reason = health.LastFailureReason is { } lastReason ? $": {lastReason}" : "";
        return $"marked down until {until} UTC (trip {health.TripCount} of {maxTrips}){reason}";
    }
}
