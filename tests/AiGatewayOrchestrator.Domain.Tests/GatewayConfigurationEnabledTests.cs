using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Xunit;

namespace AiGatewayOrchestrator.Domain.Tests;

public sealed class GatewayConfigurationEnabledTests
{
    private static readonly IReadOnlyDictionary<string, string> TestCredentials =
        new Dictionary<string, string> { ["apiKey"] = "test-key" };

    private static GatewayConfiguration Create(bool? enabled = null) =>
        enabled is { } value
            ? GatewayConfiguration.Create("gw", "openai", Priority.From(1), "gpt-4", EffortLevel.Medium, false, TestCredentials, value)
            : GatewayConfiguration.Create("gw", "openai", Priority.From(1), "gpt-4", EffortLevel.Medium, false, TestCredentials);

    [Fact]
    public void Create_WithoutEnabled_IsEnabled()
    {
        Assert.True(Create().Enabled);
    }

    [Fact]
    public void Create_Disabled_IsDisabled()
    {
        Assert.False(Create(enabled: false).Enabled);
    }

    [Fact]
    public void Disable_TurnsTheGatewayOff_AndTouchesUpdatedAt()
    {
        var config = Create();
        var before = config.UpdatedAt;

        config.Disable();

        Assert.False(config.Enabled);
        Assert.True(config.UpdatedAt >= before);
    }

    [Fact]
    public void Enable_TurnsADisabledGatewayBackOn()
    {
        var config = Create(enabled: false);

        config.Enable();

        Assert.True(config.Enabled);
    }

    [Fact]
    public void Disable_KeepsEveryOtherSetting()
    {
        var config = Create();

        config.Disable();

        Assert.Equal("gw", config.Name);
        Assert.Equal("gpt-4", config.ModelId);
        Assert.Equal(1, config.Priority.Value);
        Assert.Same(TestCredentials, config.Credentials);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Rehydrate_KeepsTheStoredSwitch(bool enabled)
    {
        var config = GatewayConfiguration.Rehydrate(
            Guid.NewGuid(), "gw", "openai", Priority.From(1), "gpt-4", EffortLevel.Medium, false,
            TestCredentials, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, enabled);

        Assert.Equal(enabled, config.Enabled);
    }

    [Fact]
    public void NoGatewaysConfigured_DefaultMessage_IsUnchanged()
    {
        Assert.Equal(
            "No gateway configurations exist. Configure at least one gateway before sending prompts.",
            new NoGatewaysConfiguredException().Message);
    }

    [Theory]
    [InlineData(1, "No active gateway: 1 gateway is disabled.")]
    [InlineData(2, "No active gateway: 2 gateways are disabled.")]
    public void NoGatewaysConfigured_AllDisabled_CountsTheDisabledGateways(int count, string expected)
    {
        Assert.Equal(expected, NoGatewaysConfiguredException.AllDisabled(count).Message);
    }
}
