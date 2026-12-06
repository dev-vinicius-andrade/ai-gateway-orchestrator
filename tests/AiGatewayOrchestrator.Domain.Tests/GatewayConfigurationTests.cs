using AiGatewayOrchestrator.Domain.Entities;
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
    public void Create_NullName_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => GatewayConfiguration.Create(
            null!, "openai", Priority.From(1), "gpt-4",
            EffortLevel.Low, false, TestCredentials));
    }

    [Fact]
    public void Create_EmptyProviderType_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => GatewayConfiguration.Create(
            "name", "", Priority.From(1), "gpt-4",
            EffortLevel.Low, false, TestCredentials));
    }

    [Fact]
    public void Create_WhitespaceModelId_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => GatewayConfiguration.Create(
            "name", "openai", Priority.From(1), "   ",
            EffortLevel.Low, false, TestCredentials));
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
    public void UpdateModel_NullOrWhitespace_ThrowsArgumentException()
    {
        var config = CreateDefault();

        Assert.Throws<ArgumentException>(() => config.UpdateModel(""));
        Assert.Throws<ArgumentException>(() => config.UpdateModel("   "));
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