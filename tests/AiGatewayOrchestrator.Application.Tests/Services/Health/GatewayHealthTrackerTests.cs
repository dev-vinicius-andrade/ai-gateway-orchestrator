using AiGatewayOrchestrator.Application.Configuration;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Application.Services.Health;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services.Health;

public sealed class GatewayHealthTrackerTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly IGatewayConfigurationRepository _configurations = Substitute.For<IGatewayConfigurationRepository>();
    private readonly IModelCatalogCache _catalogCache = Substitute.For<IModelCatalogCache>();
    private readonly InMemoryGatewayHealthRepository _health = new();
    private readonly ManualTimeProvider _clock = new(Start);
    private readonly RecordingEventRecorder _events;
    private readonly RelayCallContext _call = new("session-1", Guid.NewGuid());
    private readonly GatewayConfiguration _gateway = GatewayConfiguration.Create(
        "Primary", "anthropic-subscription", Priority.From(1), "claude-opus-5-5", EffortLevel.High, false,
        new Dictionary<string, string> { ["oauthAccessToken"] = "secret" });

    public GatewayHealthTrackerTests()
    {
        _events = new RecordingEventRecorder(_clock);
        _configurations.GetByIdAsync(_gateway.Id, Arg.Any<CancellationToken>()).Returns(_gateway);
    }

    private GatewayHealthTracker Sut(GatewayHealthOptions? options = null, IGatewayHealthRepository? repository = null) =>
        TestHealthTrackers.Create(repository ?? _health, _configurations, _events, _clock, options, _catalogCache);

    private async Task FailAsync(GatewayHealthTracker sut, int times, int? statusCode = 529)
    {
        for (var failure = 0; failure < times; failure++)
            await sut.ReportFailureAsync(_gateway, "HTTP 529", statusCode, _call);
    }

    [Fact]
    public async Task ThresholdReached_MarksTheGatewayDown_AndRecordsAGatewayDownEvent()
    {
        var sut = Sut();

        await FailAsync(sut, 10);

        var board = await sut.GetBoardAsync();
        Assert.True(board.IsDown(_gateway.Id));
        var down = Assert.Single(_events.OfKind(RelayEventKinds.GatewayDown));
        Assert.Equal((_call.SessionKey, _call.RequestId, _gateway.Id), (down.SessionKey, down.RequestId, down.GatewayId));
        Assert.Equal("marked down until 12:01:00 UTC (trip 1 of 3): HTTP 529", board.DescribeDown(_gateway.Id, sut.MaxTrips));
    }

    [Fact]
    public async Task UsedUpTrips_ParkTheGateway_SwitchingItOffAndClearingTheCatalogCache()
    {
        var sut = Sut(new GatewayHealthOptions { FailureThreshold = 1, Cooldowns = "00:00:10" });

        await FailAsync(sut, 1);
        _clock.Advance(TimeSpan.FromSeconds(11));
        await FailAsync(sut, 1);

        Assert.False(_gateway.Enabled);
        await _configurations.Received(1).UpdateAsync(_gateway, Arg.Any<CancellationToken>());
        _catalogCache.Received().Invalidate();
        var parked = Assert.Single(_events.OfKind(RelayEventKinds.GatewayParked));
        Assert.Equal("Marked down 1 times; switched off until you turn it on again.", parked.Detail);
        Assert.Equal(0, _health.Of(_gateway.Id).TripCount);
        Assert.Null(_health.Of(_gateway.Id).DownUntil);
    }

    [Fact]
    public async Task DefaultPolicy_ParksOnTheFourthTrip_WithTheContractMessage()
    {
        var sut = Sut(new GatewayHealthOptions { FailureThreshold = 1 });

        foreach (var cooldown in new[] { 1, 5, 15 })
        {
            await FailAsync(sut, 1);
            _clock.Advance(TimeSpan.FromMinutes(cooldown) + TimeSpan.FromSeconds(1));
        }
        await FailAsync(sut, 1);

        Assert.Equal(3, sut.MaxTrips);
        Assert.Equal(3, _events.OfKind(RelayEventKinds.GatewayDown).Count());
        Assert.Equal(
            "Marked down 3 times; switched off until you turn it on again.",
            Assert.Single(_events.OfKind(RelayEventKinds.GatewayParked)).Detail);
    }

    [Fact]
    public async Task ConcurrentReports_LoseNoIncrement()
    {
        var racyStore = new InMemoryGatewayHealthRepository { YieldBetweenReadAndWrite = true };
        var sut = Sut(new GatewayHealthOptions { FailureThreshold = 1000 }, racyStore);

        await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => Task.Run(() => sut.ReportFailureAsync(_gateway, "HTTP 500", 500, _call))));

        Assert.Equal(50, racyStore.Of(_gateway.Id).ConsecutiveFailures);
    }

    [Fact]
    public async Task SuccessAfterATrip_RecordsGatewayUp()
    {
        var sut = Sut(new GatewayHealthOptions { FailureThreshold = 1 });
        await FailAsync(sut, 1);
        _clock.Advance(TimeSpan.FromMinutes(2));

        await sut.ReportSuccessAsync(_gateway, _call);

        Assert.Single(_events.OfKind(RelayEventKinds.GatewayUp));
        Assert.False((await sut.GetBoardAsync()).IsDown(_gateway.Id));
    }

    [Fact]
    public async Task Repeated502s_RecordANewSessionEvent()
    {
        var sut = Sut();

        await FailAsync(sut, 3, statusCode: 502);

        var newSession = Assert.Single(_events.OfKind(RelayEventKinds.NewSession));
        Assert.Contains("generation 1", newSession.Detail);
        Assert.Equal(1, _health.Of(_gateway.Id).SessionGeneration);
    }

    [Fact]
    public async Task Reset_ClearsTheRow_SoADownGatewayIsUpAtOnce()
    {
        var sut = Sut();
        await FailAsync(sut, 10);

        await sut.ResetAsync(_gateway.Id);

        Assert.Empty(_health.Rows);
        Assert.False((await sut.GetBoardAsync()).IsDown(_gateway.Id));
    }

    [Fact]
    public async Task FailingStore_NeverFailsTheCaller()
    {
        var broken = Substitute.For<IGatewayHealthRepository>();
        broken.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("db down"));
        broken.GetAllAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("db down"));
        var sut = Sut(repository: broken);

        await sut.ReportFailureAsync(_gateway, "HTTP 500", 500, _call);
        var board = await sut.GetBoardAsync();

        Assert.False(board.IsDown(_gateway.Id));
    }

    [Fact]
    public void MaxTrips_IsTheNumberOfCooldowns()
    {
        Assert.Equal(3, Sut().MaxTrips);
        Assert.Equal(2, Sut(new GatewayHealthOptions { Cooldowns = "00:00:30,00:02:00" }).MaxTrips);
    }
}
