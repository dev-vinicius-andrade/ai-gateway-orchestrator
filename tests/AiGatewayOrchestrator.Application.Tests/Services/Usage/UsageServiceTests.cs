using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Services.Usage;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services.Usage;

public sealed class UsageServiceTests
{
    // Still 25 December in UTC, already the 26th where the clock is read.
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 1, 0, 0, TimeSpan.FromHours(3));

    private readonly IGatewayUsageStore _store = Substitute.For<IGatewayUsageStore>();

    private UsageService CreateSut() => new(_store, new ManualTimeProvider(Now));

    private void Stored(params GatewayUsage[] usage) =>
        _store.GetAsync(Arg.Any<UsagePeriod>(), Arg.Any<CancellationToken>()).Returns(usage);

    private static GatewayUsage Row(Guid gatewayId, string name, string modelId, long input, int hoursAgo = 0) =>
        new(Now.AddHours(-hoursAgo), gatewayId, name, modelId, 1, input, 10, 20, 30);

    [Theory]
    [InlineData(1, 25)]
    [InlineData(7, 19)]
    public async Task GetAsync_PeriodEndsTodayInUtc(int days, int firstDay)
    {
        Stored();

        var usage = await CreateSut().GetAsync(days);

        Assert.Equal((days, new DateOnly(2026, 12, firstDay), new DateOnly(2026, 12, 25)), (usage.Days, usage.From, usage.To));
        Assert.Empty(usage.Gateways);
        await _store.Received(1).GetAsync(UsagePeriod.Last(days, Now), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(91)]
    public async Task GetAsync_DaysOutOfRange_ThrowsBeforeReading(int days)
    {
        await Assert.ThrowsAsync<InvalidUsagePeriodException>(() => CreateSut().GetAsync(days));

        Assert.Empty(_store.ReceivedCalls());
    }

    [Fact]
    public async Task GetAsync_SumsDaysPerGatewayAndModel_BeyondThirtyTwoBits()
    {
        var gateway = Guid.NewGuid();
        Stored(
            Row(gateway, "G", "a", 3_000_000_000, hoursAgo: 24),
            Row(gateway, "G", "a", 3_000_000_000),
            Row(gateway, "G", "b", 5));

        var result = Assert.Single((await CreateSut().GetAsync(7)).Gateways);

        Assert.Equal((3L, 6_000_000_005L, 30L, 60L, 90L), (result.Requests, result.InputTokens, result.CacheReadTokens, result.CacheWriteTokens, result.OutputTokens));
        Assert.Equal([("a", 2L, 6_000_000_000L), ("b", 1L, 5L)], result.Models.Select(model => (model.ModelId, model.Requests, model.InputTokens)));
        Assert.Equal((20L, 40L, 60L), (result.Models[0].CacheReadTokens, result.Models[0].CacheWriteTokens, result.Models[0].OutputTokens));
    }

    [Fact]
    public async Task GetAsync_OrdersByTotalTokensThenName()
    {
        var (small, tieB, tieA) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        Stored(
            Row(small, "Aaa", "m", 1),
            Row(tieB, "beta", "y", 50),
            Row(tieB, "beta", "x", 50),
            Row(tieB, "beta", "z", 60),
            Row(tieA, "Alpha", "m", 250));

        var gateways = (await CreateSut().GetAsync(7)).Gateways;

        // beta: 160 + 3 x 60 = 340; Alpha: 250 + 60 = 310; Aaa: 61.
        Assert.Equal(["beta", "Alpha", "Aaa"], gateways.Select(gateway => gateway.GatewayName));
        Assert.Equal(["z", "x", "y"], gateways[0].Models.Select(model => model.ModelId));
    }

    [Fact]
    public async Task GetAsync_SameTotal_OrdersGatewaysByName()
    {
        Stored(Row(Guid.NewGuid(), "zeta", "m", 5), Row(Guid.NewGuid(), "Beta", "m", 5), Row(Guid.NewGuid(), "alpha", "m", 5));

        Assert.Equal(["alpha", "Beta", "zeta"], (await CreateSut().GetAsync(7)).Gateways.Select(gateway => gateway.GatewayName));
    }

    // The rename happened today: the newest write decides, not the busier model or the later row.
    [Fact]
    public async Task GetAsync_RenamedGateway_UsesTheNewestStoredName()
    {
        var gateway = Guid.NewGuid();
        Stored(
            Row(gateway, "New name", "a", 1),
            Row(gateway, "Old name", "b", 900, hoursAgo: 1),
            Row(gateway, "Older name", "a", 5, hoursAgo: 48));

        var result = Assert.Single((await CreateSut().GetAsync(7)).Gateways);

        Assert.Equal("New name", result.GatewayName);
        Assert.Equal(906, result.InputTokens);
    }
}
