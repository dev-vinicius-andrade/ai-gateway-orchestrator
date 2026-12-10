using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Persistence;

public sealed class PostgresApiKeyRepositoryTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<GatewayDbContext> _options;
    private readonly GatewayDbContext _context;

    public PostgresApiKeyRepositoryTests()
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

    private PostgresApiKeyRepository CreateRepository() => new(new GatewayDbContext(_options));

    private static ApiKey NewKey(string name, DateTimeOffset createdAt, char hashChar = 'a') =>
        ApiKey.Create(name, "abcdefgh", new string(hashChar, 64), createdAt);

    [Fact]
    public async Task AddAsync_ThenGetByHash_RoundTripsEveryField()
    {
        var key = NewKey("Claude Code", Now);

        await CreateRepository().AddAsync(key);

        var stored = await CreateRepository().GetByHashAsync(new string('a', 64));
        Assert.NotNull(stored);
        Assert.Equal(key.Id, stored.Id);
        Assert.Equal("Claude Code", stored.Name);
        Assert.Equal("abcdefgh", stored.Prefix);
        Assert.Equal(Now, stored.CreatedAt);
        Assert.Null(stored.LastUsedAt);
        Assert.Null(stored.RevokedAt);
    }

    [Fact]
    public async Task GetByHashAsync_UnknownHash_ReturnsNull() =>
        Assert.Null(await CreateRepository().GetByHashAsync(new string('f', 64)));

    [Fact]
    public async Task Hash_IsUnique()
    {
        await CreateRepository().AddAsync(NewKey("one", Now));

        await Assert.ThrowsAsync<DbUpdateException>(() => CreateRepository().AddAsync(NewKey("two", Now)));
    }

    [Fact]
    public async Task GetAllNewestFirstAsync_OrdersByCreationNewestFirstAndIncludesRevoked()
    {
        var oldest = NewKey("oldest", Now, 'a');
        var newest = NewKey("newest", Now.AddMinutes(2), 'b');
        var revoked = NewKey("revoked", Now.AddMinutes(1), 'c');
        revoked.Revoke(Now.AddMinutes(3));
        await CreateRepository().AddAsync(oldest);
        await CreateRepository().AddAsync(newest);
        await CreateRepository().AddAsync(revoked);

        var all = await CreateRepository().GetAllNewestFirstAsync();

        Assert.Equal(["newest", "revoked", "oldest"], all.Select(key => key.Name));
        Assert.Equal(Now.AddMinutes(3), all[1].RevokedAt);
    }

    [Fact]
    public async Task UpdateAsync_PersistsRevocation()
    {
        var key = NewKey("Claude Code", Now);
        await CreateRepository().AddAsync(key);

        key.Revoke(Now.AddHours(1));
        await CreateRepository().UpdateAsync(key);

        var stored = await CreateRepository().GetByIdAsync(key.Id);
        Assert.Equal(Now.AddHours(1), stored!.RevokedAt);
        Assert.False(stored.IsActive);
    }

    [Fact]
    public async Task UpdateAsync_UnknownKey_Throws() =>
        await Assert.ThrowsAsync<ApiKeyNotFoundException>(() => CreateRepository().UpdateAsync(NewKey("ghost", Now)));

    [Fact]
    public async Task RecordUseAsync_WritesLastUsedAt()
    {
        var key = NewKey("Claude Code", Now);
        await CreateRepository().AddAsync(key);

        await CreateRepository().RecordUseAsync(key.Id, Now.AddMinutes(5));

        var stored = await CreateRepository().GetByIdAsync(key.Id);
        Assert.Equal(Now.AddMinutes(5), stored!.LastUsedAt);
    }
}
