using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.ValueObjects;
using AiGatewayOrchestrator.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Persistence;

public sealed class PostgresAdminUserRepositoryTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<GatewayDbContext> _options;
    private readonly GatewayDbContext _context;

    public PostgresAdminUserRepositoryTests()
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

    private PostgresAdminUserRepository CreateRepository() => new(new GatewayDbContext(_options));

    private static AdminUser NewAdmin(string username = "Admin") =>
        AdminUser.Create(AdminUsername.From(username), "hash", Now);

    [Fact]
    public async Task AnyAsync_EmptyTable_ReturnsFalse() =>
        Assert.False(await CreateRepository().AnyAsync());

    [Fact]
    public async Task TryAddFirstAsync_EmptyTable_StoresTheAdmin()
    {
        var admin = NewAdmin();

        Assert.True(await CreateRepository().TryAddFirstAsync(admin));

        var stored = await CreateRepository().GetByIdAsync(admin.Id);
        Assert.NotNull(stored);
        Assert.Equal("Admin", stored.Username.Value);
        Assert.Equal("hash", stored.PasswordHash);
        Assert.Equal(Now, stored.CreatedAt);
        Assert.Equal(Now, stored.PasswordChangedAt);
        Assert.True(await CreateRepository().AnyAsync());
    }

    [Fact]
    public async Task TryAddFirstAsync_WhenAnAdminExists_ReturnsFalseAndStoresNothing()
    {
        await CreateRepository().TryAddFirstAsync(NewAdmin("first"));

        var added = await CreateRepository().TryAddFirstAsync(NewAdmin("second"));

        Assert.False(added);
        Assert.Equal(1, await _context.AdminUsers.CountAsync());
    }

    [Fact]
    public async Task NormalizedUsername_IsUnique()
    {
        _context.AdminUsers.Add(AdminUserMapping.ToEntity(NewAdmin("admin")));
        _context.AdminUsers.Add(AdminUserMapping.ToEntity(NewAdmin("ADMIN")));

        await Assert.ThrowsAsync<DbUpdateException>(() => _context.SaveChangesAsync());
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("admin")]
    [InlineData("  ADMIN ")]
    public async Task GetByUsernameAsync_IgnoresCaseAndSpaces(string typed)
    {
        await CreateRepository().TryAddFirstAsync(NewAdmin("Admin"));

        var found = await CreateRepository().GetByUsernameAsync(typed);

        Assert.NotNull(found);
        Assert.Equal("Admin", found.Username.Value);
    }

    [Fact]
    public async Task GetByUsernameAsync_Unknown_ReturnsNull()
    {
        await CreateRepository().TryAddFirstAsync(NewAdmin("Admin"));

        Assert.Null(await CreateRepository().GetByUsernameAsync("someone"));
    }

    [Fact]
    public async Task UpdateAsync_PersistsNewHashAndChangeTime()
    {
        var admin = NewAdmin();
        await CreateRepository().TryAddFirstAsync(admin);

        admin.ChangePasswordHash("new-hash", Now.AddHours(1));
        await CreateRepository().UpdateAsync(admin);

        var stored = await CreateRepository().GetByIdAsync(admin.Id);
        Assert.Equal("new-hash", stored!.PasswordHash);
        Assert.Equal(Now.AddHours(1), stored.PasswordChangedAt);
        Assert.Equal(Now, stored.CreatedAt);
    }

    [Fact]
    public async Task DeleteAllAsync_RemovesEveryAdminAndKeepsApiKeys()
    {
        await CreateRepository().TryAddFirstAsync(NewAdmin());
        _context.ApiKeys.Add(ApiKeyMapping.ToEntity(ApiKey.Create("Claude Code", "abcdefgh", new string('a', 64), Now)));
        await _context.SaveChangesAsync();

        var deleted = await CreateRepository().DeleteAllAsync();

        Assert.Equal(1, deleted);
        Assert.False(await CreateRepository().AnyAsync());
        Assert.Equal(1, await _context.ApiKeys.CountAsync());
    }
}
