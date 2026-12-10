namespace AiGatewayOrchestrator.Domain.ValueObjects;

/// <summary>
/// The circuit-breaker settings every gateway's health follows: how many consecutive failures
/// mark a gateway down, how long each down period lasts (trip 1, 2, 3, ...; one trip more parks
/// the gateway), after how long a success forgets the earlier trips, and how many consecutive
/// HTTP 502 answers start a new upstream session.
/// </summary>
public sealed class GatewayHealthPolicy
{
    private GatewayHealthPolicy(int failureThreshold, IReadOnlyList<TimeSpan> cooldowns, TimeSpan tripResetAfter, int newSessionAfter502)
    {
        FailureThreshold = failureThreshold;
        Cooldowns = cooldowns;
        TripResetAfter = tripResetAfter;
        NewSessionAfter502 = newSessionAfter502;
    }

    public static GatewayHealthPolicy Default { get; } = Create(
        failureThreshold: 10,
        [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15)],
        tripResetAfter: TimeSpan.FromHours(1),
        newSessionAfter502: 3);

    /// <summary>Consecutive failures that mark a gateway down.</summary>
    public int FailureThreshold { get; }

    /// <summary>Down period of trip 1, 2, 3, ...; the trip after the last one parks the gateway.</summary>
    public IReadOnlyList<TimeSpan> Cooldowns { get; }

    /// <summary>A success forgets the trips when the last one is older than this.</summary>
    public TimeSpan TripResetAfter { get; }

    /// <summary>Consecutive HTTP 502 answers that start a new upstream session.</summary>
    public int NewSessionAfter502 { get; }

    public static GatewayHealthPolicy Create(
        int failureThreshold,
        IReadOnlyList<TimeSpan> cooldowns,
        TimeSpan tripResetAfter,
        int newSessionAfter502)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(failureThreshold, 1);
        ArgumentNullException.ThrowIfNull(cooldowns);
        ArgumentOutOfRangeException.ThrowIfLessThan(tripResetAfter, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(newSessionAfter502, 1);
        if (cooldowns.Count == 0 || cooldowns.Any(cooldown => cooldown <= TimeSpan.Zero))
            throw new ArgumentException("At least one cooldown is required and every cooldown must be positive.", nameof(cooldowns));

        return new GatewayHealthPolicy(failureThreshold, [.. cooldowns], tripResetAfter, newSessionAfter502);
    }

    /// <summary>The down period of trip <paramref name="tripCount"/> (1-based); null once the trips are used up and the gateway is parked.</summary>
    public TimeSpan? CooldownForTrip(int tripCount) =>
        tripCount >= 1 && tripCount <= Cooldowns.Count ? Cooldowns[tripCount - 1] : null;
}
