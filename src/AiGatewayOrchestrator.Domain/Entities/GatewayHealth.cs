using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Domain.Entities;

/// <summary>
/// The circuit breaker of one gateway (immutable: every report returns a new instance).
/// <list type="bullet">
/// <item>A success clears the failure streaks and any down period, and forgets the trips when the
/// last one is older than <see cref="GatewayHealthPolicy.TripResetAfter"/>.</item>
/// <item>A failure extends the streak. The gateway trips when the streak reaches
/// <see cref="GatewayHealthPolicy.FailureThreshold"/>, or at once while it is in its trial period
/// (a down period ended and nothing succeeded since). Trips 1..n mark it down for that trip's
/// cooldown; the trip after the last cooldown parks it (switched off by the caller).</item>
/// <item>Failures while it is still down (requests already in flight) are counted but never trip it again.</item>
/// <item><see cref="GatewayHealthPolicy.NewSessionAfter502"/> consecutive HTTP 502 answers start a new
/// upstream session (<see cref="SessionGeneration"/> + 1).</item>
/// </list>
/// </summary>
public sealed record GatewayHealth
{
    public const int MaxFailureReasonLength = 300;

    private const int BadGateway = 502;

    private GatewayHealth(Guid gatewayId) => GatewayId = gatewayId;

    public Guid GatewayId { get; }
    public int ConsecutiveFailures { get; private init; }
    public int TripCount { get; private init; }
    public DateTimeOffset? DownUntil { get; private init; }
    public DateTimeOffset? LastTripAt { get; private init; }
    public DateTimeOffset? LastFailureAt { get; private init; }

    /// <summary>Why the last failure happened (credential-free, at most <see cref="MaxFailureReasonLength"/> characters).</summary>
    public string? LastFailureReason { get; private init; }

    public DateTimeOffset? LastSuccessAt { get; private init; }
    public int Consecutive502 { get; private init; }

    /// <summary>Starts at 0; each new upstream session adds 1.</summary>
    public int SessionGeneration { get; private init; }

    /// <summary>The state of a gateway nothing was ever reported for.</summary>
    public static GatewayHealth Healthy(Guid gatewayId) => new(gatewayId);

    public static GatewayHealth Rehydrate(
        Guid gatewayId,
        int consecutiveFailures,
        int tripCount,
        DateTimeOffset? downUntil,
        DateTimeOffset? lastTripAt,
        DateTimeOffset? lastFailureAt,
        string? lastFailureReason,
        DateTimeOffset? lastSuccessAt,
        int consecutive502,
        int sessionGeneration) =>
        new(gatewayId)
        {
            ConsecutiveFailures = consecutiveFailures,
            TripCount = tripCount,
            DownUntil = downUntil,
            LastTripAt = lastTripAt,
            LastFailureAt = lastFailureAt,
            LastFailureReason = lastFailureReason,
            LastSuccessAt = lastSuccessAt,
            Consecutive502 = consecutive502,
            SessionGeneration = sessionGeneration,
        };

    public bool IsDownAt(DateTimeOffset now) => DownUntil is { } until && until > now;

    /// <summary>A down period ended and no request succeeded since.</summary>
    public bool IsInTrialAt(DateTimeOffset now) => !IsDownAt(now) && TrippedSinceLastSuccess;

    public GatewayHealthState StateAt(DateTimeOffset now)
    {
        if (IsDownAt(now))
            return GatewayHealthState.Down;

        return TrippedSinceLastSuccess ? GatewayHealthState.Trial : GatewayHealthState.Up;
    }

    public GatewayHealthUpdate RecordSuccess(DateTimeOffset now, GatewayHealthPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);

        var recovered = this with
        {
            ConsecutiveFailures = 0,
            Consecutive502 = 0,
            LastSuccessAt = now,
            DownUntil = null,
            TripCount = TripsForgottenAt(now, policy) ? 0 : TripCount,
        };

        return new GatewayHealthUpdate(recovered, TrippedSinceLastSuccess ? [GatewayHealthChange.CameUp] : []);
    }

    /// <param name="reason">Credential-free reason; cut to <see cref="MaxFailureReasonLength"/> characters.</param>
    /// <param name="statusCode">The HTTP status the gateway answered with; null when none was received.</param>
    public GatewayHealthUpdate RecordFailure(DateTimeOffset now, string reason, int? statusCode, GatewayHealthPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(policy);

        var counted = this with
        {
            ConsecutiveFailures = ConsecutiveFailures + 1,
            Consecutive502 = statusCode == BadGateway ? Consecutive502 + 1 : 0,
            LastFailureAt = now,
            LastFailureReason = Truncate(reason),
        };

        return counted.TripIfDue(now, policy)
            .Then(health => health.StartNewSessionIfDue(policy));
    }

    private bool TrippedSinceLastSuccess =>
        LastTripAt is { } trippedAt && (LastSuccessAt is not { } succeededAt || trippedAt > succeededAt);

    private bool TripsForgottenAt(DateTimeOffset now, GatewayHealthPolicy policy) =>
        LastTripAt is { } trippedAt && now - trippedAt > policy.TripResetAfter;

    private GatewayHealthUpdate TripIfDue(DateTimeOffset now, GatewayHealthPolicy policy)
    {
        if (IsDownAt(now))
            return GatewayHealthUpdate.Unchanged(this);

        if (!IsInTrialAt(now) && ConsecutiveFailures < policy.FailureThreshold)
            return GatewayHealthUpdate.Unchanged(this);

        return Trip(now, policy);
    }

    private GatewayHealthUpdate Trip(DateTimeOffset now, GatewayHealthPolicy policy)
    {
        var tripCount = TripCount + 1;
        if (policy.CooldownForTrip(tripCount) is not { } cooldown)
            return new GatewayHealthUpdate(Parked(), [GatewayHealthChange.Parked]);

        var down = this with { TripCount = tripCount, LastTripAt = now, ConsecutiveFailures = 0, DownUntil = now + cooldown };
        return new GatewayHealthUpdate(down, [GatewayHealthChange.WentDown]);
    }

    // The trips are used up: the gateway gets switched off, so its breaker starts clean (state up)
    // for when someone turns it on again. Failure details and the session generation are kept.
    private GatewayHealth Parked() =>
        this with { TripCount = 0, DownUntil = null, LastTripAt = null, ConsecutiveFailures = 0 };

    private GatewayHealthUpdate StartNewSessionIfDue(GatewayHealthPolicy policy)
    {
        if (Consecutive502 < policy.NewSessionAfter502)
            return GatewayHealthUpdate.Unchanged(this);

        var renewed = this with { Consecutive502 = 0, SessionGeneration = SessionGeneration + 1 };
        return new GatewayHealthUpdate(renewed, [GatewayHealthChange.NewSession]);
    }

    private static string Truncate(string reason) =>
        reason.Length <= MaxFailureReasonLength ? reason : reason[..MaxFailureReasonLength];
}
