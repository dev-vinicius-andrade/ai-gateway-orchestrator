using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Application.Configuration;

/// <summary>
/// Configuration section <c>Gateways:Health</c> (environment <c>Gateways__Health__*</c>): the
/// circuit breaker that marks failing gateways down. See <see cref="GatewayHealthPolicy"/>.
/// </summary>
public sealed class GatewayHealthOptions
{
    public const string SectionName = "Gateways:Health";

    /// <summary>Consecutive failures that mark a gateway down. Default 10.</summary>
    public int FailureThreshold { get; set; } = 10;

    /// <summary>Comma-separated down periods of trip 1, 2, 3, ...; one trip more switches the gateway off. Default "00:01:00,00:05:00,00:15:00".</summary>
    public string Cooldowns { get; set; } = "00:01:00,00:05:00,00:15:00";

    /// <summary>A success forgets the trips when the last one is older than this. Default one hour.</summary>
    public TimeSpan TripResetAfter { get; set; } = TimeSpan.FromHours(1);

    /// <summary>Consecutive HTTP 502 answers that start a new upstream session. Default 3.</summary>
    public int NewSessionAfter502 { get; set; } = 3;

    public bool IsValid() =>
        FailureThreshold >= 1
        && TimeSpanList.ParsePositive(Cooldowns) is { Count: > 0 }
        && TripResetAfter >= TimeSpan.Zero
        && NewSessionAfter502 >= 1;

    /// <summary>The policy these settings describe; call only on valid options (startup validation guarantees it).</summary>
    public GatewayHealthPolicy ToPolicy() =>
        GatewayHealthPolicy.Create(
            FailureThreshold,
            TimeSpanList.ParsePositive(Cooldowns) ?? [],
            TripResetAfter,
            NewSessionAfter502);
}
