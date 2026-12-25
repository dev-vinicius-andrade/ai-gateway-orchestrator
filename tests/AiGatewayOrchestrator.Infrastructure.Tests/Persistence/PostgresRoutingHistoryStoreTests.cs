using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using AiGatewayOrchestrator.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Persistence;

public sealed class PostgresRoutingHistoryStoreTests : IDisposable
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<GatewayDbContext> _options;
    private readonly GatewayDbContext _context;

    public PostgresRoutingHistoryStoreTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        _options = new DbContextOptionsBuilder<GatewayDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new GatewayDbContext(_options);
        _context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private PostgresRoutingHistoryStore CreateStore(GatewayDbContext? context = null, int maxEntries = 1000) =>
        new(context ?? _context, Options.Create(new RoutingHistoryOptions { MaxEntries = maxEntries }));

    private static RoutingHistoryEntry CreateEntry(DateTimeOffset occurredAt, params RoutingAttempt[] attempts) =>
        new(Guid.NewGuid(), occurredAt, RoutingOutcome.Failed, null, null, null, null, 10, attempts);

    private static RoutingAttempt Attempt(int order, bool succeeded = false, string? message = "down") =>
        new(order, Guid.NewGuid(), $"gateway-{order}", $"type-{order}", succeeded, succeeded ? null : message);

    [Fact]
    public async Task AddAsync_ThenGetRecent_RoundTripsEveryFieldAndAttemptOrder()
    {
        var servedBy = Guid.NewGuid();
        var attempts = new[]
        {
            Attempt(1, message: "HTTP 529: overloaded"),
            Attempt(2, message: "timed out"),
            Attempt(3, message: "no provider for type 'x'"),
            new RoutingAttempt(4, servedBy, "Served gateway", "openai", true, null, "gpt-4o"),
        };
        var entry = new RoutingHistoryEntry(
            Guid.NewGuid(),
            BaseTime.AddMilliseconds(123),
            RoutingOutcome.Succeeded,
            servedBy,
            "Served gateway",
            "gpt-4o",
            77,
            4321,
            attempts,
            InputTokens: 12,
            CacheReadTokens: 3400,
            CacheWriteTokens: 0);

        await CreateStore().AddAsync(entry);
        _context.ChangeTracker.Clear();

        var stored = Assert.Single(await CreateStore().GetRecentAsync(RoutingHistoryLimit.Default));
        Assert.Equal(entry.Id, stored.Id);
        Assert.Equal(entry.OccurredAt, stored.OccurredAt);
        Assert.Equal(TimeSpan.Zero, stored.OccurredAt.Offset);
        Assert.Equal(RoutingOutcome.Succeeded, stored.Outcome);
        Assert.Equal(servedBy, stored.ServedByGatewayId);
        Assert.Equal("Served gateway", stored.ServedByGatewayName);
        Assert.Equal("gpt-4o", stored.ModelUsed);
        Assert.Equal(77, stored.TokensUsed);
        Assert.Equal((12, 3400, 0), (stored.InputTokens, stored.CacheReadTokens, stored.CacheWriteTokens));
        Assert.Equal(4321, stored.DurationMs);
        Assert.Equal(attempts, stored.Attempts);
    }

    [Fact]
    public async Task AddAsync_FailedEntry_RoundTripsNulls()
    {
        var entry = CreateEntry(BaseTime, Attempt(1));

        await CreateStore().AddAsync(entry);

        var stored = Assert.Single(await CreateStore().GetRecentAsync(RoutingHistoryLimit.Default));
        Assert.Equal(RoutingOutcome.Failed, stored.Outcome);
        Assert.Null(stored.ServedByGatewayId);
        Assert.Null(stored.ServedByGatewayName);
        Assert.Null(stored.ModelUsed);
        Assert.Null(stored.TokensUsed);
    }

    [Fact]
    public async Task GetRecentAsync_ReturnsNewestFirst()
    {
        var store = CreateStore();
        var middle = CreateEntry(BaseTime.AddMinutes(1));
        var oldest = CreateEntry(BaseTime);
        var newest = CreateEntry(BaseTime.AddMinutes(2));
        await store.AddAsync(middle);
        await store.AddAsync(oldest);
        await store.AddAsync(newest);

        var result = await store.GetRecentAsync(RoutingHistoryLimit.Default);

        Assert.Equal([newest.Id, middle.Id, oldest.Id], result.Select(e => e.Id));
    }

    [Fact]
    public async Task GetRecentAsync_HonoursLimit()
    {
        var store = CreateStore();
        for (var i = 0; i < 5; i++)
            await store.AddAsync(CreateEntry(BaseTime.AddSeconds(i)));

        var result = await store.GetRecentAsync(RoutingHistoryLimit.From(2));

        Assert.Equal([BaseTime.AddSeconds(4), BaseTime.AddSeconds(3)], result.Select(e => e.OccurredAt));
    }

    [Fact]
    public async Task AddAsync_BeyondMaxEntries_KeepsOnlyTheNewest()
    {
        var store = CreateStore(maxEntries: 3);
        for (var i = 0; i < 6; i++)
            await store.AddAsync(CreateEntry(BaseTime.AddSeconds(i)));

        var remaining = await _context.RoutingHistoryEntries.CountAsync();
        var result = await store.GetRecentAsync(RoutingHistoryLimit.Default);

        Assert.Equal(3, remaining);
        Assert.Equal([BaseTime.AddSeconds(5), BaseTime.AddSeconds(4), BaseTime.AddSeconds(3)], result.Select(e => e.OccurredAt));
    }

    [Fact]
    public async Task AddAsync_OlderEntryArrivingLate_IsPrunedInsteadOfANewerOne()
    {
        var store = CreateStore(maxEntries: 2);
        await store.AddAsync(CreateEntry(BaseTime.AddSeconds(10)));
        await store.AddAsync(CreateEntry(BaseTime.AddSeconds(20)));

        await store.AddAsync(CreateEntry(BaseTime));

        var result = await store.GetRecentAsync(RoutingHistoryLimit.Default);
        Assert.Equal([BaseTime.AddSeconds(20), BaseTime.AddSeconds(10)], result.Select(e => e.OccurredAt));
    }

    [Fact]
    public async Task AddAsync_TwoStoresPruningTheSameRows_BothSucceed()
    {
        using var otherContext = new GatewayDbContext(_options);
        var first = CreateStore(maxEntries: 1);
        var second = CreateStore(otherContext, maxEntries: 1);
        await first.AddAsync(CreateEntry(BaseTime));

        await second.AddAsync(CreateEntry(BaseTime.AddSeconds(1)));
        await first.AddAsync(CreateEntry(BaseTime.AddSeconds(2)));

        var result = await first.GetRecentAsync(RoutingHistoryLimit.Default);
        Assert.Equal(BaseTime.AddSeconds(2), Assert.Single(result).OccurredAt);
    }

    [Fact]
    public async Task GetRecentAsync_ReadsHistoryOfGatewaysThatNoLongerExist()
    {
        var deletedGateway = Guid.NewGuid();
        var entry = new RoutingHistoryEntry(
            Guid.NewGuid(), BaseTime, RoutingOutcome.Succeeded, deletedGateway, "Gone", "m", 1, 5,
            [new RoutingAttempt(1, deletedGateway, "Gone", "openai", true, null)]);

        await CreateStore().AddAsync(entry);

        var stored = Assert.Single(await CreateStore().GetRecentAsync(RoutingHistoryLimit.Default));
        Assert.Equal("Gone", stored.ServedByGatewayName);
        Assert.Equal("Gone", Assert.Single(stored.Attempts).GatewayName);
    }

    [Fact]
    public async Task AddAsync_RoundTripsTheModelOfEveryAttempt()
    {
        var gateway = Guid.NewGuid();
        var attempts = new[]
        {
            new RoutingAttempt(1, gateway, "G1", "anthropic-subscription", false, "HTTP 404", "claude-a"),
            new RoutingAttempt(2, gateway, "G1", "anthropic-subscription", true, null, "claude-b"),
        };

        await CreateStore().AddAsync(CreateEntry(BaseTime, attempts));
        _context.ChangeTracker.Clear();

        var stored = Assert.Single(await CreateStore().GetRecentAsync(RoutingHistoryLimit.Default));
        Assert.Equal(["claude-a", "claude-b"], stored.Attempts.Select(attempt => attempt.ModelId));
    }

    // Rows written before attempts recorded their model have no ModelId in the attempts JSON.
    [Fact]
    public async Task GetRecentAsync_ReadsOldAttemptsWithoutAModelAsNull()
    {
        var gateway = Guid.NewGuid();
        _context.RoutingHistoryEntries.Add(new RoutingHistoryEntryEntity
        {
            Id = Guid.NewGuid(),
            OccurredAt = BaseTime.UtcDateTime,
            Outcome = nameof(RoutingOutcome.Failed),
            DurationMs = 3,
            AttemptsJson = $$"""[{"Order":1,"GatewayId":"{{gateway}}","GatewayName":"Old","ProviderType":"openai","Succeeded":false,"FailureMessage":"timed out"}]""",
        });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var stored = Assert.Single(await CreateStore().GetRecentAsync(RoutingHistoryLimit.Default));
        Assert.Equal(new RoutingAttempt(1, gateway, "Old", "openai", false, "timed out"), Assert.Single(stored.Attempts));
        Assert.Null(stored.Attempts[0].ModelId);
    }

    // Rows written before input and cache tokens were recorded only have TokensUsed.
    [Fact]
    public async Task GetRecentAsync_ReadsOldRowsWithoutInputAndCacheTokensAsNull()
    {
        _context.RoutingHistoryEntries.Add(new RoutingHistoryEntryEntity
        {
            Id = Guid.NewGuid(),
            OccurredAt = BaseTime.UtcDateTime,
            Outcome = nameof(RoutingOutcome.Succeeded),
            TokensUsed = 42,
        });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var stored = Assert.Single(await CreateStore().GetRecentAsync(RoutingHistoryLimit.Default));
        Assert.Equal(42, stored.TokensUsed);
        Assert.Null(stored.InputTokens);
        Assert.Null(stored.CacheReadTokens);
        Assert.Null(stored.CacheWriteTokens);
    }
}
