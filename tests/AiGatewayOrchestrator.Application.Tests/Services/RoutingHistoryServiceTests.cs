using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services;

public sealed class RoutingHistoryServiceTests
{
    private readonly IRoutingHistoryStore _store = Substitute.For<IRoutingHistoryStore>();

    [Fact]
    public async Task GetRecentAsync_MapsEntriesAndAttemptsInStoreOrder()
    {
        var gatewayA = Guid.NewGuid();
        var gatewayB = Guid.NewGuid();
        var served = new RoutingHistoryEntry(
            Guid.NewGuid(),
            new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero),
            RoutingOutcome.Succeeded,
            gatewayB,
            "B",
            "gpt-4o",
            12,
            340,
            [new RoutingAttempt(1, gatewayA, "A", "anthropic", false, "HTTP 529"), new RoutingAttempt(2, gatewayB, "B", "openai", true, null)]);
        var failed = new RoutingHistoryEntry(
            Guid.NewGuid(),
            new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero),
            RoutingOutcome.Failed,
            null,
            null,
            null,
            null,
            15,
            [new RoutingAttempt(1, gatewayA, "A", "anthropic", false, "down")]);
        _store.GetRecentAsync(RoutingHistoryLimit.From(10), Arg.Any<CancellationToken>()).Returns([served, failed]);

        var result = await new RoutingHistoryService(_store).GetRecentAsync(10);

        Assert.Equal(2, result.Count);
        Assert.Equal(served.Id, result[0].Id);
        Assert.Equal("succeeded", result[0].Outcome);
        Assert.Equal(gatewayB, result[0].ServedByGatewayId);
        Assert.Equal("B", result[0].ServedByGatewayName);
        Assert.Equal("gpt-4o", result[0].ModelUsed);
        Assert.Equal(12, result[0].TokensUsed);
        Assert.Equal(340, result[0].DurationMs);
        Assert.Equal([1, 2], result[0].Attempts.Select(a => a.Order));
        Assert.Equal("HTTP 529", result[0].Attempts[0].FailureMessage);
        Assert.True(result[0].Attempts[1].Succeeded);
        Assert.Equal("failed", result[1].Outcome);
        Assert.Null(result[1].ServedByGatewayId);
        Assert.Null(result[1].TokensUsed);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(201)]
    public async Task GetRecentAsync_LimitOutOfRange_ThrowsWithoutReadingStore(int limit)
    {
        await Assert.ThrowsAsync<InvalidRoutingHistoryLimitException>(
            () => new RoutingHistoryService(_store).GetRecentAsync(limit));

        await _store.DidNotReceiveWithAnyArgs().GetRecentAsync(default, default);
    }
}
