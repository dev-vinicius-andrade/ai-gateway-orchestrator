using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.ValueObjects;
using AiGatewayOrchestrator.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Persistence;

public sealed class GatewayCredentialsEncryptionTests : IDisposable
{
    private const string Secret = "sk-very-secret-123";
    private const string LegacyJson = """{"apiKey":"sk-very-secret-123","region":"us-east-1"}""";

    private readonly SqliteConnection _connection;
    private readonly GatewayDbContext _context;
    private readonly PostgresGatewayConfigurationRepository _repository;

    public GatewayCredentialsEncryptionTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<GatewayDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new GatewayDbContext(options);
        _context.Database.EnsureCreated();

        _repository = CreateRepository(new EphemeralDataProtectionProvider());
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task AddAsync_StoresCredentialsEncrypted_WithoutTheSecret()
    {
        var configuration = CreateConfiguration();

        await _repository.AddAsync(configuration);

        var stored = await ReadStoredCredentialsAsync(configuration.Id);
        Assert.StartsWith(GatewayCredentialsProtector.EncryptedPrefix, stored, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, stored);
        Assert.DoesNotContain("apiKey", stored);
    }

    [Fact]
    public async Task RoundTrip_ThroughGetAll_DecryptsCredentials()
    {
        var configuration = CreateConfiguration();
        await _repository.AddAsync(configuration);

        var all = await _repository.GetAllOrderedByPriorityAsync();

        var retrieved = Assert.Single(all);
        Assert.Equal(Secret, retrieved.Credentials["apiKey"]);
        Assert.Equal("us-east-1", retrieved.Credentials["region"]);
    }

    [Fact]
    public async Task UpdateAsync_StoresNewCredentialsEncrypted()
    {
        var configuration = CreateConfiguration();
        await _repository.AddAsync(configuration);
        _context.ChangeTracker.Clear();

        configuration.UpdateCredentials(new Dictionary<string, string> { ["apiKey"] = "sk-rotated-456" });
        await _repository.UpdateAsync(configuration);

        var stored = await ReadStoredCredentialsAsync(configuration.Id);
        Assert.StartsWith(GatewayCredentialsProtector.EncryptedPrefix, stored, StringComparison.Ordinal);
        Assert.DoesNotContain("sk-rotated-456", stored);
        var retrieved = await _repository.GetByIdAsync(configuration.Id);
        Assert.Equal("sk-rotated-456", retrieved!.Credentials["apiKey"]);
    }

    [Fact]
    public async Task LegacyPlaintextRow_IsReadable()
    {
        var id = await SeedRowAsync(LegacyJson);

        var retrieved = await _repository.GetByIdAsync(id);

        Assert.NotNull(retrieved);
        Assert.Equal(Secret, retrieved!.Credentials["apiKey"]);
        Assert.Equal("us-east-1", retrieved.Credentials["region"]);
    }

    [Fact]
    public async Task LegacyPlaintextRow_IsEncryptedOnNextSave()
    {
        var id = await SeedRowAsync(LegacyJson);
        var configuration = await _repository.GetByIdAsync(id);

        configuration!.UpdateModel("model-2");
        await _repository.UpdateAsync(configuration);

        var stored = await ReadStoredCredentialsAsync(id);
        Assert.StartsWith(GatewayCredentialsProtector.EncryptedPrefix, stored, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, stored);
        var reloaded = await _repository.GetByIdAsync(id);
        Assert.Equal(Secret, reloaded!.Credentials["apiKey"]);
    }

    [Fact]
    public async Task TamperedValue_ThrowsTypedErrorNamingTheGateway()
    {
        var configuration = CreateConfiguration();
        await _repository.AddAsync(configuration);
        var stored = await ReadStoredCredentialsAsync(configuration.Id);
        await OverwriteStoredCredentialsAsync(configuration.Id, Tamper(stored));

        var exception = await Assert.ThrowsAsync<GatewayCredentialsUnreadableException>(
            () => _repository.GetByIdAsync(configuration.Id));

        Assert.Equal(configuration.Id, exception.GatewayId);
        Assert.Contains(configuration.Id.ToString(), exception.Message);
    }

    [Fact]
    public async Task ValueEncryptedWithAnotherKeyRing_ThrowsTypedError()
    {
        var configuration = CreateConfiguration();
        await _repository.AddAsync(configuration);
        var repositoryWithOtherKeys = CreateRepository(new EphemeralDataProtectionProvider());

        var exception = await Assert.ThrowsAsync<GatewayCredentialsUnreadableException>(
            () => repositoryWithOtherKeys.GetAllOrderedByPriorityAsync());

        Assert.Equal(configuration.Id, exception.GatewayId);
        Assert.DoesNotContain(Secret, exception.ToString());
    }

    [Theory]
    [InlineData("enc:v1:")]
    [InlineData("enc:v1:not base64 at all!")]
    [InlineData("enc:v1:CfDJ8AAAAAAAAAAAAAAAAAAAAAA")]
    public async Task UndecryptableValue_ThrowsTypedError(string storedValue)
    {
        var id = await SeedRowAsync(storedValue);

        var exception = await Assert.ThrowsAsync<GatewayCredentialsUnreadableException>(
            () => _repository.GetByIdAsync(id));

        Assert.Equal(id, exception.GatewayId);
    }

    [Fact]
    public async Task MalformedLegacyJson_ThrowsTypedError()
    {
        var id = await SeedRowAsync("{not json");

        var exception = await Assert.ThrowsAsync<GatewayCredentialsUnreadableException>(
            () => _repository.GetByIdAsync(id));

        Assert.Equal(id, exception.GatewayId);
    }

    private PostgresGatewayConfigurationRepository CreateRepository(IDataProtectionProvider dataProtectionProvider) =>
        new(_context, new GatewayConfigurationMapping(new GatewayCredentialsProtector(dataProtectionProvider)));

    private static GatewayConfiguration CreateConfiguration() =>
        GatewayConfiguration.Create(
            "encrypted",
            "api-key",
            Priority.From(1),
            "model-1",
            EffortLevel.Medium,
            ultraMode: false,
            new Dictionary<string, string> { ["apiKey"] = Secret, ["region"] = "us-east-1" });

    private async Task<Guid> SeedRowAsync(string storedCredentials)
    {
        var id = Guid.NewGuid();
        _context.GatewayConfigurations.Add(new GatewayConfigurationEntity
        {
            Id = id,
            Name = "legacy",
            ProviderType = "api-key",
            Priority = 1,
            ModelId = "model-1",
            EffortLevel = EffortLevel.Medium.Value,
            CredentialsJson = storedCredentials,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
        return id;
    }

    private async Task<string> ReadStoredCredentialsAsync(Guid id)
    {
        var entity = await _context.GatewayConfigurations.AsNoTracking().SingleAsync(e => e.Id == id);
        return entity.CredentialsJson;
    }

    private async Task OverwriteStoredCredentialsAsync(Guid id, string storedCredentials)
    {
        var entity = await _context.GatewayConfigurations.SingleAsync(e => e.Id == id);
        entity.CredentialsJson = storedCredentials;
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }

    private static string Tamper(string storedValue)
    {
        var index = storedValue.Length / 2;
        var replacement = storedValue[index] == 'A' ? 'B' : 'A';
        return string.Concat(storedValue.AsSpan(0, index), replacement.ToString(), storedValue.AsSpan(index + 1));
    }
}
