using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.DTOs;

/// <summary>A gateway's circuit-breaker state, as part of every gateway configuration response.</summary>
public sealed class GatewayHealthResponse
{
    /// <summary>up | down | trial (a down period ended and nothing succeeded since).</summary>
    public string State { get; set; } = "up";

    /// <summary>End of the current down period; null unless <see cref="State"/> is down.</summary>
    public DateTimeOffset? DownUntil { get; set; }

    public int ConsecutiveFailures { get; set; }

    /// <summary>Times the gateway was marked down since its trips were last forgotten.</summary>
    public int TripCount { get; set; }

    /// <summary>Trips before the gateway is switched off (the configured cooldowns count, 3 by default).</summary>
    public int MaxTrips { get; set; }

    public DateTimeOffset? LastFailureAt { get; set; }

    /// <summary>Credential-free reason of the last failure.</summary>
    public string? LastFailureReason { get; set; }

    public DateTimeOffset? LastSuccessAt { get; set; }

    public static GatewayHealthResponse From(GatewayHealth health, DateTimeOffset now, int maxTrips)
    {
        var state = health.StateAt(now);
        return new GatewayHealthResponse
        {
            State = StateName(state),
            DownUntil = state == GatewayHealthState.Down ? health.DownUntil?.ToUniversalTime() : null,
            ConsecutiveFailures = health.ConsecutiveFailures,
            TripCount = health.TripCount,
            MaxTrips = maxTrips,
            LastFailureAt = health.LastFailureAt?.ToUniversalTime(),
            LastFailureReason = health.LastFailureReason,
            LastSuccessAt = health.LastSuccessAt?.ToUniversalTime(),
        };
    }

    private static string StateName(GatewayHealthState state) => state switch
    {
        GatewayHealthState.Down => "down",
        GatewayHealthState.Trial => "trial",
        _ => "up",
    };
}
