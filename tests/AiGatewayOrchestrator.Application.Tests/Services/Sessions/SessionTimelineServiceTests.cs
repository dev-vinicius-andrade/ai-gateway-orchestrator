using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Application.Services.Sessions;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Records;
using NSubstitute;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services.Sessions;

public sealed class SessionTimelineServiceTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly IRelayEventStore _store = Substitute.For<IRelayEventStore>();

    private SessionTimelineService CreateSut() => new(_store);

    [Fact]
    public async Task Sessions_DefaultTo50_AndMapEveryField()
    {
        _store.GetSessionsAsync(50, Arg.Any<CancellationToken>()).Returns(
            [new RelaySessionSummary("s1", At, At.AddMinutes(5), 4, 1, 2, 1, "Backup", "Fix the build")]);

        var session = Assert.Single(await CreateSut().GetSessionsAsync(limit: null));

        Assert.Equal(("s1", At, At.AddMinutes(5)), (session.SessionKey, session.FirstSeenAt, session.LastActivityAt));
        Assert.Equal((4, 1, 2, 1), (session.Requests, session.FailedRequests, session.Switches, session.Takeovers));
        Assert.Equal(("Backup", "Fix the build"), (session.LastGatewayName, session.LastPromptPreview));
    }

    [Fact]
    public async Task SessionEvents_DefaultTo500_PassAfterThrough_AndCarryTheSessionKey()
    {
        var after = At.AddMinutes(-1);
        var relayEvent = RelayEvent.Create("s1", Guid.NewGuid(), At, RelayEventKinds.RequestStarted, model: "claude-opus-5-5", promptPreview: "hi");
        _store.GetSessionEventsAsync("s1", after, 500, Arg.Any<CancellationToken>()).Returns([relayEvent]);

        var response = Assert.Single(await CreateSut().GetSessionEventsAsync("s1", after, limit: null));

        Assert.Equal("s1", response.SessionKey);
        Assert.Equal((relayEvent.Id, relayEvent.RequestId, At), (response.Id, response.RequestId, response.OccurredAt));
        Assert.Equal((RelayEventKinds.RequestStarted, "claude-opus-5-5", "hi"), (response.Kind, response.Model, response.PromptPreview));
    }

    [Fact]
    public async Task RecentEvents_DefaultTo200_AndCarryEachEventsSessionKey()
    {
        _store.GetRecentAsync(null, 200, Arg.Any<CancellationToken>()).Returns(
            [RelayEvent.Create("s2", Guid.NewGuid(), At, RelayEventKinds.GatewayDown), RelayEvent.Create("s1", Guid.NewGuid(), At, RelayEventKinds.RequestStarted)]);

        var events = await CreateSut().GetRecentEventsAsync(after: null, limit: null);

        Assert.Equal(["s2", "s1"], events.Select(relayEvent => relayEvent.SessionKey));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(201)]
    public async Task Sessions_LimitOutOfRange_IsRejected(int limit) =>
        await Assert.ThrowsAsync<InvalidRelayEventQueryException>(() => CreateSut().GetSessionsAsync(limit));

    [Theory]
    [InlineData(0)]
    [InlineData(1001)]
    public async Task SessionEvents_LimitOutOfRange_IsRejected(int limit) =>
        await Assert.ThrowsAsync<InvalidRelayEventQueryException>(() => CreateSut().GetSessionEventsAsync("s1", null, limit));

    [Theory]
    [InlineData(0)]
    [InlineData(501)]
    public async Task RecentEvents_LimitOutOfRange_IsRejected(int limit) =>
        await Assert.ThrowsAsync<InvalidRelayEventQueryException>(() => CreateSut().GetRecentEventsAsync(null, limit));

    [Fact]
    public async Task SessionEvents_BlankKey_IsRejected() =>
        await Assert.ThrowsAsync<InvalidRelayEventQueryException>(() => CreateSut().GetSessionEventsAsync(" ", null, null));
}
