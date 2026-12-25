using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using AiGatewayOrchestrator.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Persistence;

public sealed class PostgresGatewayConfigurationRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly GatewayDbContext _context;
    private readonly PostgresGatewayConfigurationRepository _repository;

    public PostgresGatewayConfigurationRepositoryTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<GatewayDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new GatewayDbContext(options);
        _context.Database.EnsureCreated();

        var mapping = new GatewayConfigurationMapping(
            new GatewayCredentialsProtector(new EphemeralDataProtectionProvider()));
        _repository = new PostgresGatewayConfigurationRepository(_context, mapping);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task AddAsync_PersistsConfiguration_AndReturnsIt()
    {
        var configuration = CreateTestConfiguration("test-config", "api-key", 1);

        var result = await _repository.AddAsync(configuration);

        Assert.Same(configuration, result);
        var retrieved = await _repository.GetByIdAsync(configuration.Id);
        Assert.NotNull(retrieved);
        Assert.Equal(configuration.Name, retrieved!.Name);
        Assert.Equal(configuration.ProviderType, retrieved.ProviderType);
        Assert.Equal(configuration.Priority.Value, retrieved.Priority.Value);
        Assert.Equal(configuration.ModelId, retrieved.ModelId);
        Assert.Equal(configuration.EffortLevel.Value, retrieved.EffortLevel.Value);
        Assert.Equal(configuration.UltraMode, retrieved.UltraMode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AddAsync_PersistsTheEnabledSwitch(bool enabled)
    {
        var configuration = GatewayConfiguration.Create(
            "switch", "api-key", Priority.From(1), "m", EffortLevel.Medium, false, new Dictionary<string, string>(), enabled);

        await _repository.AddAsync(configuration);
        _context.ChangeTracker.Clear();

        var retrieved = await _repository.GetByIdAsync(configuration.Id);
        Assert.Equal(enabled, retrieved!.Enabled);
    }

    [Fact]
    public async Task UpdateAsync_PersistsDisableAndEnable()
    {
        var configuration = CreateTestConfiguration("switch", "api-key", 1);
        await _repository.AddAsync(configuration);

        configuration.Disable();
        await _repository.UpdateAsync(configuration);
        _context.ChangeTracker.Clear();
        Assert.False((await _repository.GetByIdAsync(configuration.Id))!.Enabled);

        configuration.Enable();
        await _repository.UpdateAsync(configuration);
        _context.ChangeTracker.Clear();
        Assert.True((await _repository.GetByIdAsync(configuration.Id))!.Enabled);
    }

    [Fact]
    public async Task RowInsertedWithoutTheEnabledColumn_ReadsAsEnabled()
    {
        // FallbackModelIds is listed only because SQLite (EnsureCreated) has no column default;
        // on PostgreSQL the AddGatewayFallbackModels migration gives existing rows an empty array.
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await _context.Database.ExecuteSqlAsync(
            $"""INSERT INTO "GatewayConfigurations" ("Id", "Name", "ProviderType", "Priority", "ModelId", "EffortLevel", "UltraMode", "CredentialsJson", "CreatedAt", "UpdatedAt", "FallbackModelIds") VALUES ({id}, 'legacy', 'api-key', 1, 'm', 'medium', 0, '[]', {now}, {now}, '[]')""");

        var columnDefault = await _context.Database
            .SqlQueryRaw<bool>("""SELECT "Enabled" AS "Value" FROM "GatewayConfigurations" WHERE "Name" = 'legacy'""")
            .SingleAsync();

        Assert.True(columnDefault);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsNull_WhenNotFound()
    {
        var result = await _repository.GetByIdAsync(Guid.NewGuid());

        Assert.Null(result);
    }

    [Fact]
    public async Task GetAllOrderedByPriorityAsync_ReturnsConfigurations_OrderedByPriority()
    {
        var low = CreateTestConfiguration("low-priority", "api-key", 3);
        var high = CreateTestConfiguration("high-priority", "api-key", 1);
        var medium = CreateTestConfiguration("medium-priority", "api-key", 2);

        await _repository.AddAsync(low);
        await _repository.AddAsync(high);
        await _repository.AddAsync(medium);

        var results = await _repository.GetAllOrderedByPriorityAsync();

        Assert.Equal(3, results.Count);
        Assert.Equal("high-priority", results[0].Name);
        Assert.Equal("medium-priority", results[1].Name);
        Assert.Equal("low-priority", results[2].Name);
    }

    [Fact]
    public async Task GetAllOrderedByPriorityAsync_SamePriority_OrdersByCreatedAtThenId()
    {
        var baseTime = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var newest = Rehydrate(Guid.Parse("00000000-0000-0000-0000-000000000001"), "newest", 2, baseTime.AddMinutes(2));
        var tieHighId = Rehydrate(Guid.Parse("00000000-0000-0000-0000-0000000000ff"), "tie-high-id", 2, baseTime);
        var tieLowId = Rehydrate(Guid.Parse("00000000-0000-0000-0000-000000000002"), "tie-low-id", 2, baseTime);
        var firstPriority = Rehydrate(Guid.Parse("00000000-0000-0000-0000-000000000003"), "priority-1-wins", 1, baseTime.AddDays(1));

        // Inserted in an order that differs from the expected one.
        await _repository.AddAsync(newest);
        await _repository.AddAsync(tieHighId);
        await _repository.AddAsync(firstPriority);
        await _repository.AddAsync(tieLowId);

        var results = await _repository.GetAllOrderedByPriorityAsync();

        Assert.Equal(["priority-1-wins", "tie-low-id", "tie-high-id", "newest"], results.Select(r => r.Name));
    }

    [Fact]
    public async Task UpdateAsync_PersistsRename()
    {
        var configuration = CreateTestConfiguration("original", "api-key", 1);
        await _repository.AddAsync(configuration);

        configuration.Rename("renamed");
        await _repository.UpdateAsync(configuration);

        var updated = await _repository.GetByIdAsync(configuration.Id);
        Assert.Equal("renamed", updated!.Name);
    }

    [Fact]
    public async Task UpdateAsync_ModifiesExistingConfiguration()
    {
        var configuration = CreateTestConfiguration("original", "api-key", 1);
        await _repository.AddAsync(configuration);

        configuration.UpdateModel("new-model-id");
        configuration.UpdatePriority(Priority.From(5));

        await _repository.UpdateAsync(configuration);

        var updated = await _repository.GetByIdAsync(configuration.Id);
        Assert.NotNull(updated);
        Assert.Equal("new-model-id", updated!.ModelId);
        Assert.Equal(5, updated.Priority.Value);
    }

    [Fact]
    public async Task UpdateAsync_ThrowsGatewayNotFoundException_WhenNotExists()
    {
        var configuration = CreateTestConfiguration("ghost", "api-key", 1);

        await Assert.ThrowsAsync<GatewayNotFoundException>(
            () => _repository.UpdateAsync(configuration));
    }

    [Fact]
    public async Task DeleteAsync_RemovesConfiguration()
    {
        var configuration = CreateTestConfiguration("to-delete", "api-key", 1);
        await _repository.AddAsync(configuration);

        await _repository.DeleteAsync(configuration.Id);

        var result = await _repository.GetByIdAsync(configuration.Id);
        Assert.Null(result);
    }

    [Fact]
    public async Task DeleteAsync_ThrowsGatewayNotFoundException_WhenNotExists()
    {
        await Assert.ThrowsAsync<GatewayNotFoundException>(
            () => _repository.DeleteAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task RoundTrip_PreservesCredentials()
    {
        var credentials = new Dictionary<string, string>
        {
            ["apiKey"] = "sk-test-123",
            ["region"] = "us-east-1"
        };
        var configuration = GatewayConfiguration.Create(
            "cred-test", "api-key", Priority.From(1), "model-1",
            EffortLevel.Medium, ultraMode: false, credentials);

        await _repository.AddAsync(configuration);
        var retrieved = await _repository.GetByIdAsync(configuration.Id);

        Assert.NotNull(retrieved);
        Assert.Equal("sk-test-123", retrieved!.Credentials["apiKey"]);
        Assert.Equal("us-east-1", retrieved.Credentials["region"]);
    }

    [Fact]
    public async Task AddAsync_RoundTripsTheFallbackModelsInOrder()
    {
        var configuration = GatewayConfiguration.Create(
            "fallbacks", "api-key", Priority.From(1), "primary", EffortLevel.Medium, false, new Dictionary<string, string>(),
            fallbackModelIds: ["second", "third"]);

        await _repository.AddAsync(configuration);
        _context.ChangeTracker.Clear();

        var retrieved = await _repository.GetByIdAsync(configuration.Id);
        Assert.Equal(["primary", "second", "third"], retrieved!.Models);
    }

    [Fact]
    public async Task AddAsync_WithoutFallbackModels_ReadsAnEmptyList()
    {
        var configuration = CreateTestConfiguration("plain", "api-key", 1);

        await _repository.AddAsync(configuration);
        _context.ChangeTracker.Clear();

        var retrieved = await _repository.GetByIdAsync(configuration.Id);
        Assert.Empty(retrieved!.FallbackModelIds);
    }

    [Fact]
    public async Task UpdateAsync_PersistsChangedAndClearedFallbackModels()
    {
        var configuration = CreateTestConfiguration("switch", "api-key", 1);
        await _repository.AddAsync(configuration);

        configuration.UpdateFallbackModels(["a", "b"]);
        await _repository.UpdateAsync(configuration);
        _context.ChangeTracker.Clear();
        Assert.Equal(["a", "b"], (await _repository.GetByIdAsync(configuration.Id))!.FallbackModelIds);

        configuration.UpdateFallbackModels([]);
        await _repository.UpdateAsync(configuration);
        _context.ChangeTracker.Clear();
        Assert.Empty((await _repository.GetByIdAsync(configuration.Id))!.FallbackModelIds);
    }

    [Fact]
    public async Task AddAsync_RoundTripsTheModelMappingsInOrder()
    {
        var configuration = GatewayConfiguration.Create(
            "mappings", "api-key", Priority.From(1), "primary", EffortLevel.Medium, false, new Dictionary<string, string>(),
            modelMappings: [new("haiku", "small"), new("s\"onnet", "medium")]);

        await _repository.AddAsync(configuration);
        _context.ChangeTracker.Clear();

        var retrieved = await _repository.GetByIdAsync(configuration.Id);
        Assert.Equal([new ModelMapping("haiku", "small"), new ModelMapping("s\"onnet", "medium")], retrieved!.ModelMappings);
    }

    [Fact]
    public async Task UpdateAsync_PersistsChangedAndClearedModelMappings()
    {
        var configuration = CreateTestConfiguration("switch", "api-key", 1);
        await _repository.AddAsync(configuration);

        configuration.UpdateModelMappings([new("haiku", "small")]);
        await _repository.UpdateAsync(configuration);
        _context.ChangeTracker.Clear();
        Assert.Equal([new ModelMapping("haiku", "small")], (await _repository.GetByIdAsync(configuration.Id))!.ModelMappings);

        configuration.UpdateModelMappings([]);
        await _repository.UpdateAsync(configuration);
        _context.ChangeTracker.Clear();
        Assert.Empty((await _repository.GetByIdAsync(configuration.Id))!.ModelMappings);
    }

    // The column default is what the AddGatewayModelMappings migration gives existing rows.
    [Fact]
    public async Task RowWithoutModelMappings_ReadsAsAnEmptyList()
    {
        var configuration = CreateTestConfiguration("legacy", "api-key", 1);
        await _repository.AddAsync(configuration);
        await _context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO "GatewayConfigurations" ("Id", "Name", "ProviderType", "Priority", "ModelId", "EffortLevel", "UltraMode", "CredentialsJson", "CreatedAt", "UpdatedAt", "FallbackModelIds")
            SELECT '00000000-0000-0000-0000-0000000000AA', 'copy', "ProviderType", 2, "ModelId", "EffortLevel", "UltraMode", "CredentialsJson", "CreatedAt", "UpdatedAt", "FallbackModelIds"
            FROM "GatewayConfigurations"
            """);

        var retrieved = await _repository.GetByIdAsync(Guid.Parse("00000000-0000-0000-0000-0000000000AA"));

        Assert.Empty(retrieved!.ModelMappings);
    }

    private static GatewayConfiguration Rehydrate(Guid id, string name, int priority, DateTimeOffset createdAt) =>
        GatewayConfiguration.Rehydrate(
            id, name, "api-key", Priority.From(priority), "test-model", EffortLevel.Medium,
            ultraMode: false, new Dictionary<string, string>(), createdAt, createdAt);

    private static GatewayConfiguration CreateTestConfiguration(string name, string providerType, int priority) =>
        GatewayConfiguration.Create(
            name,
            providerType,
            Priority.From(priority),
            "test-model",
            EffortLevel.Medium,
            ultraMode: false,
            new Dictionary<string, string>());
}