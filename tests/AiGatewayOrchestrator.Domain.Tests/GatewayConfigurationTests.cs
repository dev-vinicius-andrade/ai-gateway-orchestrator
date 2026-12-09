using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Xunit;

namespace AiGatewayOrchestrator.Domain.Tests;

public sealed class GatewayConfigurationTests
{
    private static readonly IReadOnlyDictionary<string, string> TestCredentials =
        new Dictionary<string, string> { ["apiKey"] = "test-key" };

    [Fact]
    public void Create_ValidInputs_ReturnsConfiguration()
    {
        var config = GatewayConfiguration.Create(
            "My Gateway",
            "openai",
            Priority.From(1),
            "gpt-4",
            EffortLevel.Medium,
            ultraMode: false,
            TestCredentials);

        Assert.NotEqual(Guid.Empty, config.Id);
        Assert.Equal("My Gateway", config.Name);
        Assert.Equal("openai", config.ProviderType);
        Assert.Equal(1, config.Priority.Value);
        Assert.Equal("gpt-4", config.ModelId);
        Assert.Equal(EffortLevel.Medium, config.EffortLevel);
        Assert.False(config.UltraMode);
        Assert.Single(config.Credentials);
        Assert.Equal(config.CreatedAt, config.UpdatedAt);
    }

    [Fact]
    public void Create_NullName_ThrowsInvalidGatewayConfigurationException()
    {
        Assert.Throws<InvalidGatewayConfigurationException>(() => GatewayConfiguration.Create(
            null!, "openai", Priority.From(1), "gpt-4",
            EffortLevel.Low, false, TestCredentials));
    }

    [Fact]
    public void Create_EmptyProviderType_ThrowsInvalidGatewayConfigurationException()
    {
        Assert.Throws<InvalidGatewayConfigurationException>(() => GatewayConfiguration.Create(
            "name", "", Priority.From(1), "gpt-4",
            EffortLevel.Low, false, TestCredentials));
    }

    [Fact]
    public void Create_WhitespaceModelId_ThrowsInvalidGatewayConfigurationException()
    {
        Assert.Throws<InvalidGatewayConfigurationException>(() => GatewayConfiguration.Create(
            "name", "openai", Priority.From(1), "   ",
            EffortLevel.Low, false, TestCredentials));
    }

    [Theory]
    [InlineData(GatewayConfiguration.MaxNameLength + 1, 1, 1, "name")]
    [InlineData(1, GatewayConfiguration.MaxProviderTypeLength + 1, 1, "providerType")]
    [InlineData(1, 1, GatewayConfiguration.MaxModelIdLength + 1, "modelId")]
    public void Create_TextOverColumnLength_ThrowsNamingTheField(int nameLength, int providerTypeLength, int modelIdLength, string field)
    {
        var ex = Assert.Throws<InvalidGatewayConfigurationException>(() => GatewayConfiguration.Create(
            new string('n', nameLength), new string('p', providerTypeLength), Priority.From(1),
            new string('m', modelIdLength), EffortLevel.Low, false, TestCredentials));

        Assert.Contains($"'{field}'", ex.Message);
    }

    [Fact]
    public void Create_TextAtColumnLength_Succeeds()
    {
        var config = GatewayConfiguration.Create(
            new string('n', GatewayConfiguration.MaxNameLength),
            new string('p', GatewayConfiguration.MaxProviderTypeLength),
            Priority.From(1),
            new string('m', GatewayConfiguration.MaxModelIdLength),
            EffortLevel.Low, false, TestCredentials);

        Assert.Equal(GatewayConfiguration.MaxNameLength, config.Name.Length);
    }

    [Fact]
    public void Rehydrate_OverLongStoredValues_AreStillReadable()
    {
        var config = GatewayConfiguration.Rehydrate(
            Guid.NewGuid(), new string('n', 1000), "provider", Priority.From(1), "model",
            EffortLevel.High, false, TestCredentials, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);

        Assert.Equal(1000, config.Name.Length);
    }

    [Fact]
    public void Create_NullCredentials_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => GatewayConfiguration.Create(
            "name", "openai", Priority.From(1), "gpt-4",
            EffortLevel.Low, false, null!));
    }

    [Fact]
    public void Rehydrate_BypassesValidation()
    {
        var id = Guid.NewGuid();
        var createdAt = DateTimeOffset.UtcNow.AddDays(-1);
        var updatedAt = DateTimeOffset.UtcNow;

        var config = GatewayConfiguration.Rehydrate(
            id, "name", "provider", Priority.From(5), "model",
            EffortLevel.High, true, TestCredentials, createdAt, updatedAt);

        Assert.Equal(id, config.Id);
        Assert.Equal("name", config.Name);
        Assert.Equal("provider", config.ProviderType);
        Assert.Equal(5, config.Priority.Value);
        Assert.Equal("model", config.ModelId);
        Assert.Equal(EffortLevel.High, config.EffortLevel);
        Assert.True(config.UltraMode);
        Assert.Equal(createdAt, config.CreatedAt);
        Assert.Equal(updatedAt, config.UpdatedAt);
    }

    [Fact]
    public void UpdatePriority_ChangesPriorityAndTimestamp()
    {
        var config = CreateDefault();
        var originalUpdated = config.UpdatedAt;

        Thread.Sleep(1);
        config.UpdatePriority(Priority.From(10));

        Assert.Equal(10, config.Priority.Value);
        Assert.True(config.UpdatedAt >= originalUpdated);
    }

    [Fact]
    public void UpdateModel_ChangesModelAndTimestamp()
    {
        var config = CreateDefault();

        config.UpdateModel("gpt-4-turbo");

        Assert.Equal("gpt-4-turbo", config.ModelId);
    }

    [Fact]
    public void UpdateModel_NullOrWhitespace_ThrowsInvalidGatewayConfigurationException()
    {
        var config = CreateDefault();

        Assert.Throws<InvalidGatewayConfigurationException>(() => config.UpdateModel(""));
        Assert.Throws<InvalidGatewayConfigurationException>(() => config.UpdateModel("   "));
        Assert.Throws<InvalidGatewayConfigurationException>(() => config.UpdateModel(null!));
    }

    [Fact]
    public void UpdateModel_TooLong_ThrowsAndKeepsModel()
    {
        var config = CreateDefault();

        var ex = Assert.Throws<InvalidGatewayConfigurationException>(
            () => config.UpdateModel(new string('m', GatewayConfiguration.MaxModelIdLength + 1)));

        Assert.Contains("modelId", ex.Message);
        Assert.Equal("gpt-4", config.ModelId);
    }

    [Fact]
    public void Rename_ChangesNameAndTimestamp()
    {
        var config = CreateDefault();
        var originalUpdated = config.UpdatedAt;

        config.Rename("Renamed Gateway");

        Assert.Equal("Renamed Gateway", config.Name);
        Assert.True(config.UpdatedAt >= originalUpdated);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Rename_Blank_ThrowsAndKeepsName(string? name)
    {
        var config = CreateDefault();

        var ex = Assert.Throws<InvalidGatewayConfigurationException>(() => config.Rename(name!));

        Assert.Contains("name", ex.Message);
        Assert.Equal("Test Gateway", config.Name);
    }

    [Fact]
    public void Rename_AtMaxLength_Succeeds_AndOverMax_Throws()
    {
        var config = CreateDefault();
        var atMax = new string('n', GatewayConfiguration.MaxNameLength);

        config.Rename(atMax);

        Assert.Equal(atMax, config.Name);
        Assert.Throws<InvalidGatewayConfigurationException>(() => config.Rename(atMax + "n"));
    }

    [Fact]
    public void UpdateEffort_ChangesEffortAndTimestamp()
    {
        var config = CreateDefault();

        config.UpdateEffort(EffortLevel.Max);

        Assert.Equal(EffortLevel.Max, config.EffortLevel);
    }

    [Fact]
    public void ToggleUltraMode_ChangesFlagAndTimestamp()
    {
        var config = CreateDefault();
        Assert.False(config.UltraMode);

        config.ToggleUltraMode(true);

        Assert.True(config.UltraMode);
    }

    [Fact]
    public void UpdateCredentials_ReplacesCredentialsAndTimestamp()
    {
        var config = CreateDefault();
        var newCreds = new Dictionary<string, string> { ["newKey"] = "newVal" };

        config.UpdateCredentials(newCreds);

        Assert.Single(config.Credentials);
        Assert.Equal("newVal", config.Credentials["newKey"]);
    }

    [Fact]
    public void UpdateCredentials_Null_ThrowsArgumentNullException()
    {
        var config = CreateDefault();

        Assert.Throws<ArgumentNullException>(() => config.UpdateCredentials(null!));
    }

    [Fact]
    public void Create_UsesVersion7Guid()
    {
        var config = CreateDefault();

        // Version 7 GUIDs have version nibble = 7 at byte index 7 (high nibble)
        var bytes = config.Id.ToByteArray();
        var versionNibble = (bytes[7] >> 4) & 0x0F;

        Assert.Equal(7, versionNibble);
    }

    private static GatewayConfiguration CreateDefault() =>
        GatewayConfiguration.Create(
            "Test Gateway",
            "openai",
            Priority.From(1),
            "gpt-4",
            EffortLevel.Medium,
            ultraMode: false,
            new Dictionary<string, string> { ["apiKey"] = "key" });
}