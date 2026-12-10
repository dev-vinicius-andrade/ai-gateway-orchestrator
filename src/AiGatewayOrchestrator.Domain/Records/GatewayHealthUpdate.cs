using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Domain.Records;

/// <summary>Where a gateway stands in the circuit breaker at a given moment.</summary>
public enum GatewayHealthState
{
    /// <summary>Routable, no recent trip.</summary>
    Up,

    /// <summary>Marked down: skipped until its down period ends.</summary>
    Down,

    /// <summary>A down period ended and no request succeeded since: the next failure marks it down again.</summary>
    Trial,
}

/// <summary>Something a health report changed that the gateway's owner should hear about.</summary>
public enum GatewayHealthChange
{
    /// <summary>The gateway was marked down for its trip's cooldown.</summary>
    WentDown,

    /// <summary>First success after a trip.</summary>
    CameUp,

    /// <summary>The trips were used up: the gateway must be switched off until someone turns it on again.</summary>
    Parked,

    /// <summary>Repeated HTTP 502 answers: the next request uses a new upstream session.</summary>
    NewSession,
}

/// <summary>A gateway's health after one report, plus what changed (in the order it happened).</summary>
public sealed record GatewayHealthUpdate(GatewayHealth Health, IReadOnlyList<GatewayHealthChange> Changes)
{
    public static GatewayHealthUpdate Unchanged(GatewayHealth health) => new(health, []);

    public bool Has(GatewayHealthChange change) => Changes.Contains(change);

    /// <summary>Applies the next rule to this update's health; the changes of both are kept in order.</summary>
    public GatewayHealthUpdate Then(Func<GatewayHealth, GatewayHealthUpdate> next)
    {
        var following = next(Health);
        return new GatewayHealthUpdate(following.Health, [.. Changes, .. following.Changes]);
    }
}
