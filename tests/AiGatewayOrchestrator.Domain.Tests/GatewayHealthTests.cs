using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Xunit;

namespace AiGatewayOrchestrator.Domain.Tests;

/// <summary>The circuit-breaker rules of <see cref="GatewayHealth"/> under the default policy (10 failures; 1, 5, 15 min).</summary>
public sealed class GatewayHealthTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly GatewayHealthPolicy Policy = GatewayHealthPolicy.Default;
    private static readonly Guid GatewayId = Guid.NewGuid();

    private static GatewayHealth Fail(GatewayHealth health, int times, DateTimeOffset at, int? statusCode = 529)
    {
        for (var failure = 0; failure < times; failure++)
            health = health.RecordFailure(at, "HTTP 529", statusCode, Policy).Health;

        return health;
    }

    private static GatewayHealthUpdate FailOnce(GatewayHealth health, DateTimeOffset at, int? statusCode = 529, string reason = "HTTP 529") =>
        health.RecordFailure(at, reason, statusCode, Policy);

    [Fact]
    public void Healthy_IsUpWithNothingRecorded()
    {
        var health = GatewayHealth.Healthy(GatewayId);

        Assert.Equal(GatewayHealthState.Up, health.StateAt(Start));
        Assert.Equal(0, health.ConsecutiveFailures);
        Assert.Equal(0, health.TripCount);
        Assert.Null(health.DownUntil);
        Assert.Equal(0, health.SessionGeneration);
    }

    [Fact]
    public void Failure_BelowThreshold_CountsWithoutTripping()
    {
        var update = FailOnce(Fail(GatewayHealth.Healthy(GatewayId), 8, Start), Start, reason: "timed out");

        Assert.Empty(update.Changes);
        Assert.Equal(9, update.Health.ConsecutiveFailures);
        Assert.Equal(GatewayHealthState.Up, update.Health.StateAt(Start));
        Assert.Equal(Start, update.Health.LastFailureAt);
        Assert.Equal("timed out", update.Health.LastFailureReason);
    }

    [Fact]
    public void TenthFailure_TripsForTheFirstCooldown()
    {
        var update = FailOnce(Fail(GatewayHealth.Healthy(GatewayId), 9, Start), Start);

        Assert.Equal([GatewayHealthChange.WentDown], update.Changes);
        Assert.Equal(1, update.Health.TripCount);
        Assert.Equal(Start, update.Health.LastTripAt);
        Assert.Equal(0, update.Health.ConsecutiveFailures);
        Assert.Equal(Start.AddMinutes(1), update.Health.DownUntil);
        Assert.Equal(GatewayHealthState.Down, update.Health.StateAt(Start.AddSeconds(59)));
    }

    [Fact]
    public void FailureWhileDown_IsCountedButDoesNotTripAgain()
    {
        var down = Fail(GatewayHealth.Healthy(GatewayId), 10, Start);

        var update = FailOnce(down, Start.AddSeconds(10));

        Assert.Empty(update.Changes);
        Assert.Equal(1, update.Health.TripCount);
        Assert.Equal(Start.AddMinutes(1), update.Health.DownUntil);
    }

    [Fact]
    public void AfterTheCooldown_GatewayIsOnTrial_AndOneFailureTripsItForTheNextCooldown()
    {
        var down = Fail(GatewayHealth.Healthy(GatewayId), 10, Start);
        var trialAt = Start.AddMinutes(2);
        Assert.Equal(GatewayHealthState.Trial, down.StateAt(trialAt));

        var update = FailOnce(down, trialAt);

        Assert.Equal([GatewayHealthChange.WentDown], update.Changes);
        Assert.Equal(2, update.Health.TripCount);
        Assert.Equal(trialAt.AddMinutes(5), update.Health.DownUntil);
    }

    [Fact]
    public void SuccessOnTrial_ComesUpAndClearsStreaks_ButKeepsRecentTrips()
    {
        var down = Fail(GatewayHealth.Healthy(GatewayId), 10, Start);
        var at = Start.AddMinutes(2);

        var update = down.RecordSuccess(at, Policy);

        Assert.Equal([GatewayHealthChange.CameUp], update.Changes);
        Assert.Equal(GatewayHealthState.Up, update.Health.StateAt(at));
        Assert.Equal(0, update.Health.ConsecutiveFailures);
        Assert.Equal(at, update.Health.LastSuccessAt);
        Assert.Null(update.Health.DownUntil);
        Assert.Equal(1, update.Health.TripCount);
    }

    [Fact]
    public void Success_LongAfterTheLastTrip_ForgetsTheTrips()
    {
        var down = Fail(GatewayHealth.Healthy(GatewayId), 10, Start);

        var update = down.RecordSuccess(Start.AddHours(1).AddSeconds(1), Policy);

        Assert.Equal(0, update.Health.TripCount);
    }

    [Fact]
    public void SuccessWithoutAnEarlierTrip_ChangesNothingWorthAnnouncing()
    {
        var update = Fail(GatewayHealth.Healthy(GatewayId), 3, Start).RecordSuccess(Start, Policy);

        Assert.Empty(update.Changes);
        Assert.Equal(0, update.Health.ConsecutiveFailures);
    }

    [Fact]
    public void FourthTrip_ParksTheGateway_AndResetsTheBreaker()
    {
        var health = Fail(GatewayHealth.Healthy(GatewayId), 10, Start);
        health = FailOnce(health, Start.AddMinutes(2)).Health;
        health = FailOnce(health, Start.AddMinutes(8)).Health;
        Assert.Equal(3, health.TripCount);

        var update = FailOnce(health, Start.AddMinutes(30));

        Assert.Equal([GatewayHealthChange.Parked], update.Changes);
        Assert.Equal(0, update.Health.TripCount);
        Assert.Null(update.Health.DownUntil);
        Assert.Null(update.Health.LastTripAt);
        Assert.Equal(0, update.Health.ConsecutiveFailures);
        Assert.Equal(GatewayHealthState.Up, update.Health.StateAt(Start.AddMinutes(30)));
    }

    [Fact]
    public void ThreeConsecutive502s_StartANewSession()
    {
        var health = Fail(GatewayHealth.Healthy(GatewayId), 2, Start, statusCode: 502);

        var update = FailOnce(health, Start, statusCode: 502);

        Assert.Equal([GatewayHealthChange.NewSession], update.Changes);
        Assert.Equal(1, update.Health.SessionGeneration);
        Assert.Equal(0, update.Health.Consecutive502);
    }

    [Fact]
    public void A502StreakBrokenByAnotherFailure_StartsOver()
    {
        var health = Fail(GatewayHealth.Healthy(GatewayId), 2, Start, statusCode: 502);
        health = FailOnce(health, Start, statusCode: null, reason: "timed out").Health;

        var update = FailOnce(health, Start, statusCode: 502);

        Assert.Empty(update.Changes);
        Assert.Equal(1, update.Health.Consecutive502);
        Assert.Equal(0, update.Health.SessionGeneration);
    }

    [Fact]
    public void Success_ClearsThe502Streak()
    {
        var health = Fail(GatewayHealth.Healthy(GatewayId), 2, Start, statusCode: 502).RecordSuccess(Start, Policy).Health;

        Assert.Equal(0, health.Consecutive502);
    }

    [Fact]
    public void TenthFailureAsThirdConsecutive502_TripsAndStartsANewSession()
    {
        var health = Fail(GatewayHealth.Healthy(GatewayId), 7, Start);
        health = Fail(health, 2, Start, statusCode: 502);

        var update = FailOnce(health, Start, statusCode: 502);

        Assert.Equal([GatewayHealthChange.WentDown, GatewayHealthChange.NewSession], update.Changes);
    }

    [Fact]
    public void LongFailureReason_IsCutToTheColumnLength()
    {
        var update = FailOnce(GatewayHealth.Healthy(GatewayId), Start, reason: new string('x', 400));

        Assert.Equal(GatewayHealth.MaxFailureReasonLength, update.Health.LastFailureReason!.Length);
    }

    [Fact]
    public void Rehydrate_KeepsEveryField()
    {
        var health = GatewayHealth.Rehydrate(GatewayId, 4, 2, Start.AddMinutes(5), Start, Start.AddSeconds(1), "HTTP 502", Start.AddSeconds(-5), 1, 3);

        Assert.Equal((4, 2, 1, 3), (health.ConsecutiveFailures, health.TripCount, health.Consecutive502, health.SessionGeneration));
        Assert.Equal(Start.AddMinutes(5), health.DownUntil);
        Assert.Equal("HTTP 502", health.LastFailureReason);
    }

    [Fact]
    public void Policy_CooldownForTrip_IsNullOnceTheTripsAreUsedUp()
    {
        Assert.Equal(TimeSpan.FromMinutes(1), Policy.CooldownForTrip(1));
        Assert.Equal(TimeSpan.FromMinutes(15), Policy.CooldownForTrip(3));
        Assert.Null(Policy.CooldownForTrip(4));
    }

    [Fact]
    public void Policy_RejectsMissingOrNonPositiveCooldowns()
    {
        Assert.Throws<ArgumentException>(() => GatewayHealthPolicy.Create(10, [], TimeSpan.FromHours(1), 3));
        Assert.Throws<ArgumentException>(() => GatewayHealthPolicy.Create(10, [TimeSpan.Zero], TimeSpan.FromHours(1), 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => GatewayHealthPolicy.Create(0, [TimeSpan.FromMinutes(1)], TimeSpan.FromHours(1), 3));
    }
}
