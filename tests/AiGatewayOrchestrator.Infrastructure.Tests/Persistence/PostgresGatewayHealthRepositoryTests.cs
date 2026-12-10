using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.ValueObjects;
using AiGatewayOrchestrator.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Persistence;

public sealed class PostgresGatewayHealthRepositoryTests : IDisposable
{
    private static readonly DateTimeOffset At = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<GatewayDbContext> _options;
    private readonly GatewayDbContext _context;
    private readonly PostgresGatewayConfigurationRepository _gateways;
    private readonly PostgresGatewayHealthRepository _repository;

    public PostgresGatewayHealthRepositoryTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<GatewayDbContext>().UseSqlite(_connection).Options;
        _context = new GatewayDbContext(_options);
        _context.Database.EnsureCreated();
        _gateways = new PostgresGatewayConfigurationRepository(
            _context,
            new GatewayConfigurationMapping(new GatewayCredentialsProtector(new EphemeralDataProtectionProvider())));
        _repository = new PostgresGatewayHealthRepository(_context);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private async Task<GatewayConfiguration> AddGatewayAsync(string name = "Primary")
    {
        var gateway = GatewayConfiguration.Create(name, "anthropic-subscription", Priority.From(1), "m", EffortLevel.High, false, new Dictionary<string, string>());
        await _gateways.AddAsync(gateway);
        return gateway;
    }

    private static GatewayHealth Health(Guid gatewayId, int failures = 3, int generation = 0) =>
        GatewayHealth.Rehydrate(gatewayId, failures, 1, At.AddMinutes(1), At, At.AddSeconds(5), "HTTP 529", At.AddMinutes(-1), 2, generation);

    [Fact]
    public async Task GetAsync_WithoutARow_IsHealthy()
    {
        var health = await _repository.GetAsync(Guid.NewGuid());

        Assert.Equal(0, health.ConsecutiveFailures);
        Assert.Null(health.DownUntil);
    }

    [Fact]
    public async Task SaveAsync_InsertsThenUpdates_RoundTrippingEveryField()
    {
        var gateway = await AddGatewayAsync();
        await _repository.SaveAsync(Health(gateway.Id, failures: 3));

        await _repository.SaveAsync(Health(gateway.Id, failures: 4, generation: 2));

        await using var fresh = new GatewayDbContext(_options);
        var stored = await new PostgresGatewayHealthRepository(fresh).GetAsync(gateway.Id);
        Assert.Equal((4, 1, 2, 2), (stored.ConsecutiveFailures, stored.TripCount, stored.Consecutive502, stored.SessionGeneration));
        Assert.Equal((At.AddMinutes(1), At, At.AddSeconds(5), At.AddMinutes(-1)), (stored.DownUntil, stored.LastTripAt, stored.LastFailureAt, stored.LastSuccessAt));
        Assert.Equal("HTTP 529", stored.LastFailureReason);
        Assert.Single(await _repository.GetAllAsync());
    }

    [Fact]
    public async Task DeleteAsync_RemovesTheRow_AndIgnoresAMissingOne()
    {
        var gateway = await AddGatewayAsync();
        await _repository.SaveAsync(Health(gateway.Id));

        await _repository.DeleteAsync(gateway.Id);
        await _repository.DeleteAsync(gateway.Id);

        Assert.Empty(await _repository.GetAllAsync());
    }

    [Fact]
    public async Task DeletingTheGateway_DeletesItsHealthRow()
    {
        var gateway = await AddGatewayAsync();
        var other = await AddGatewayAsync("Backup");
        await _repository.SaveAsync(Health(gateway.Id));
        await _repository.SaveAsync(Health(other.Id));

        await _gateways.DeleteAsync(gateway.Id);

        var remaining = Assert.Single(await _repository.GetAllAsync());
        Assert.Equal(other.Id, remaining.GatewayId);
    }

    [Fact]
    public async Task SaveAsync_ForAnUnknownGateway_IsRefusedByTheForeignKey() =>
        await Assert.ThrowsAsync<DbUpdateException>(() => _repository.SaveAsync(Health(Guid.NewGuid())));
}
