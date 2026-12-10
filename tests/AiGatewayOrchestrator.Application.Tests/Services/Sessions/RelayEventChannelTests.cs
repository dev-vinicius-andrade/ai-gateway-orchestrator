using System.Diagnostics;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Application.Services.Sessions;
using AiGatewayOrchestrator.Application.Tests.Services.Auth;
using AiGatewayOrchestrator.Domain.Records;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services.Sessions;

public sealed class RelayEventChannelTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly ManualTimeProvider _clock = new(Start);
    private readonly ListLogger<RelayEventChannel> _logger = new();
    private readonly RelayCallContext _call = new("session-1", Guid.NewGuid());

    private static List<RelayEvent> Drain(RelayEventChannel channel)
    {
        var events = new List<RelayEvent>();
        while (channel.Reader.TryRead(out var relayEvent))
            events.Add(relayEvent);

        return events;
    }

    [Fact]
    public void Record_WithNoReader_NeverBlocks_AndDropsTheOldestWithOneWarning()
    {
        var channel = new RelayEventChannel(_clock, _logger, capacity: 10);
        var watch = Stopwatch.StartNew();

        for (var index = 0; index < 500; index++)
            channel.Record(_call, new RelayEventDraft(RelayEventKinds.RequestStarted) { Detail = index.ToString() });

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5));
        Assert.Equal(490, channel.DroppedCount);
        var kept = Drain(channel);
        Assert.Equal([.. Enumerable.Range(490, 10).Select(index => index.ToString())], kept.Select(relayEvent => relayEvent.Detail));
        Assert.Single(_logger.Entries, entry => entry.Level == LogLevel.Warning);
    }

    [Fact]
    public void Record_StampsStrictlyIncreasingTimes_EvenWithinOneClockTick()
    {
        var channel = new RelayEventChannel(_clock, _logger);

        for (var index = 0; index < 3; index++)
            channel.Record(_call, new RelayEventDraft(RelayEventKinds.AttemptFailed));
        _clock.Advance(TimeSpan.FromSeconds(1));
        channel.Record(_call, new RelayEventDraft(RelayEventKinds.RequestCompleted));

        var times = Drain(channel).Select(relayEvent => relayEvent.OccurredAt).ToList();
        Assert.Equal([Start, Start.AddTicks(10), Start.AddTicks(20), Start.AddSeconds(1)], times);
    }

    [Fact]
    public void Record_CarriesTheCallAndTheDraft()
    {
        var channel = new RelayEventChannel(_clock, _logger);
        var gatewayId = Guid.NewGuid();

        channel.Record(_call, new RelayEventDraft(RelayEventKinds.GatewayDown) { GatewayId = gatewayId, GatewayName = "Primary", Detail = "down" });

        var relayEvent = Assert.Single(Drain(channel));
        Assert.Equal((_call.SessionKey, _call.RequestId), (relayEvent.SessionKey, relayEvent.RequestId));
        Assert.Equal((RelayEventKinds.GatewayDown, gatewayId, "Primary", "down"), (relayEvent.Kind, relayEvent.GatewayId, relayEvent.GatewayName, relayEvent.Detail));
    }

    [Fact]
    public async Task Complete_EndsTheReaderAfterWhatIsQueued()
    {
        var channel = new RelayEventChannel(_clock, _logger);
        channel.Record(_call, new RelayEventDraft(RelayEventKinds.RequestStarted));

        channel.Complete();

        Assert.True(await channel.Reader.WaitToReadAsync());
        Assert.Single(Drain(channel));
        Assert.False(await channel.Reader.WaitToReadAsync());
    }
}
