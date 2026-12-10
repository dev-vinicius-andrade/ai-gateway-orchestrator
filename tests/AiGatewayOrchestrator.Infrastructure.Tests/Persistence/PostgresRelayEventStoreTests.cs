using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Persistence;

public sealed class PostgresRelayEventStoreTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<GatewayDbContext> _options;
    private readonly GatewayDbContext _context;

    public PostgresRelayEventStoreTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<GatewayDbContext>().UseSqlite(_connection).Options;
        _context = new GatewayDbContext(_options);
        _context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private PostgresRelayEventStore Store() => new(new GatewayDbContext(_options));

    private static RelayEvent Event(
        string session,
        int secondsAfterStart,
        string kind,
        string? gateway = null,
        string? preview = null,
        Guid? requestId = null) =>
        RelayEvent.Create(
            session,
            requestId ?? Guid.NewGuid(),
            Start.AddSeconds(secondsAfterStart),
            kind,
            gatewayId: gateway is null ? null : Guid.NewGuid(),
            gatewayName: gateway,
            detail: $"{kind} detail",
            model: "claude-opus-5-5",
            inputTokens: 10,
            outputTokens: 20,
            promptPreview: preview);

    private async Task AddAsync(params RelayEvent[] events) => await Store().AddRangeAsync(events);

    [Fact]
    public async Task AddRange_ThenSessionEvents_RoundTripsEveryField_OldestFirst()
    {
        var requestId = Guid.NewGuid();
        var completed = Event("s1", 5, RelayEventKinds.RequestCompleted, "Primary", requestId: requestId);
        var started = Event("s1", 0, RelayEventKinds.RequestStarted, preview: "fix it", requestId: requestId);
        await AddAsync(completed, started, Event("s2", 1, RelayEventKinds.RequestStarted));

        var events = await Store().GetSessionEventsAsync("s1", after: null, limit: 10);

        Assert.Equal([started, completed], events);
    }

    [Fact]
    public async Task SessionEvents_After_ReturnsOnlyNewerOnes_UpToTheLimit()
    {
        await AddAsync(
            Event("s1", 0, RelayEventKinds.RequestStarted),
            Event("s1", 1, RelayEventKinds.AttemptFailed),
            Event("s1", 2, RelayEventKinds.GatewaySwitched),
            Event("s1", 3, RelayEventKinds.RequestCompleted));

        var events = await Store().GetSessionEventsAsync("s1", after: Start.AddSeconds(1), limit: 1);

        Assert.Equal(RelayEventKinds.GatewaySwitched, Assert.Single(events).Kind);
    }

    [Fact]
    public async Task Recent_IsNewestFirstAcrossSessions_HonouringAfterAndLimit()
    {
        await AddAsync(
            Event("s1", 0, RelayEventKinds.RequestStarted),
            Event("s2", 1, RelayEventKinds.RequestStarted),
            Event("s1", 2, RelayEventKinds.RequestCompleted),
            Event("s2", 3, RelayEventKinds.RequestFailed));

        var recent = await Store().GetRecentAsync(after: Start, limit: 2);

        Assert.Equal([("s2", RelayEventKinds.RequestFailed), ("s1", RelayEventKinds.RequestCompleted)], recent.Select(e => (e.SessionKey, e.Kind)));
    }

    [Fact]
    public async Task Sessions_AddUpEachSession_NewestActivityFirst()
    {
        await AddAsync(
            Event("s1", 0, RelayEventKinds.RequestStarted, preview: "first prompt"),
            Event("s1", 1, RelayEventKinds.AttemptFailed, "Primary"),
            Event("s1", 2, RelayEventKinds.GatewaySwitched, "Backup"),
            Event("s1", 3, RelayEventKinds.RequestCompleted, "Backup"),
            Event("s1", 4, RelayEventKinds.RequestStarted, preview: "second prompt"),
            Event("s1", 5, RelayEventKinds.Takeover, "Third"),
            Event("s1", 6, RelayEventKinds.RequestFailed),
            Event("s2", 10, RelayEventKinds.RequestStarted),
            Event("s2", 11, RelayEventKinds.RequestCompleted, "Primary"));

        var sessions = await Store().GetSessionsAsync(limit: 10);

        Assert.Equal(["s2", "s1"], sessions.Select(session => session.SessionKey));
        var s1 = sessions[1];
        Assert.Equal((Start, Start.AddSeconds(6)), (s1.FirstSeenAt, s1.LastActivityAt));
        Assert.Equal((2, 1, 1, 1), (s1.Requests, s1.FailedRequests, s1.Switches, s1.Takeovers));
        Assert.Equal(("Third", "second prompt"), (s1.LastGatewayName, s1.LastPromptPreview));
        Assert.Null(sessions[0].LastPromptPreview);
        Assert.Equal("Primary", sessions[0].LastGatewayName);
    }

    [Fact]
    public async Task Sessions_HonourTheLimit()
    {
        await AddAsync(Event("s1", 0, RelayEventKinds.RequestStarted), Event("s2", 1, RelayEventKinds.RequestStarted), Event("s3", 2, RelayEventKinds.RequestStarted));

        var sessions = await Store().GetSessionsAsync(limit: 2);

        Assert.Equal(["s3", "s2"], sessions.Select(session => session.SessionKey));
    }

    [Fact]
    public async Task DeleteOlderThan_RemovesOnlyOlderEvents()
    {
        await AddAsync(Event("s1", 0, RelayEventKinds.RequestStarted), Event("s1", 10, RelayEventKinds.RequestCompleted));

        var deleted = await Store().DeleteOlderThanAsync(Start.AddSeconds(5));

        Assert.Equal(1, deleted);
        Assert.Equal(RelayEventKinds.RequestCompleted, Assert.Single(await Store().GetRecentAsync(null, 10)).Kind);
    }
}
