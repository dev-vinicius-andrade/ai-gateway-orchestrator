using AiGatewayOrchestrator.Application.Services.Usage;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services.Usage;

public sealed class GatewayUsageChannelTests
{
    private readonly ManualTimeProvider _clock = new(new DateTimeOffset(2026, 12, 25, 23, 59, 59, TimeSpan.Zero));
    private readonly GatewayConfiguration _gateway =
        GatewayConfiguration.Create("Primary", "anthropic-api-key", Priority.From(1), "m", EffortLevel.High, false, new Dictionary<string, string>());

    private GatewayUsageChannel Channel(int capacity = 10) => new(_clock, NullLogger<GatewayUsageChannel>.Instance, capacity);

    private static List<GatewayUsage> Drain(GatewayUsageChannel channel)
    {
        var usage = new List<GatewayUsage>();
        while (channel.Reader.TryRead(out var next))
            usage.Add(next);
        return usage;
    }

    [Fact]
    public void RecordAttempt_StampsTheUtcDayWhenRecorded()
    {
        var channel = Channel();

        channel.RecordAttempt(_gateway, "m", new TokenUsage(1, null, null, 2), served: true);
        _clock.Advance(TimeSpan.FromSeconds(1));
        channel.RecordAttempt(_gateway, "m", new TokenUsage(1, null, null, 2), served: true);

        Assert.Equal([new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 26)], Drain(channel).Select(usage => usage.Day));
    }

    [Fact]
    public void RecordAttempt_NothingToCount_IsIgnored()
    {
        var channel = Channel();

        channel.RecordAttempt(_gateway, "m", TokenUsage.None, served: false);
        channel.RecordAttempt(_gateway, "m", new TokenUsage(0, 0, 0, 0), served: false);

        Assert.Empty(Drain(channel));
    }

    [Fact]
    public void RecordAttempt_FullQueue_DropsTheOldestWithoutBlocking()
    {
        var channel = Channel(capacity: 2);

        for (var output = 1; output <= 3; output++)
            channel.RecordAttempt(_gateway, "m", new TokenUsage(null, null, null, output), served: true);

        Assert.Equal([2L, 3L], Drain(channel).Select(usage => usage.OutputTokens));
    }
}
