using AiGatewayOrchestrator.Application.Configuration;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Configuration;

public sealed class GatewaysOptionsTests
{
    private static IGatewayProvider Provider(string providerType)
    {
        var provider = Substitute.For<IGatewayProvider>();
        provider.ProviderType.Returns(providerType);
        return provider;
    }

    // Registered deliberately out of the listing order.
    private static readonly IGatewayProvider[] RegisteredProviders =
        [Provider("api-key"), Provider("anthropic-api-key"), Provider("anthropic-subscription")];

    private static ProviderTypePolicy Policy(string? enabledProviderTypes) =>
        new(Options.Create(new GatewaysOptions { EnabledProviderTypes = enabledProviderTypes }), RegisteredProviders);

    private static GatewayConfiguration Gateway(string providerType, bool enabled = true) =>
        GatewayConfiguration.Create("gw", providerType, Priority.From(1), "m", EffortLevel.Medium, false, new Dictionary<string, string>(), enabled);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" , ,")]
    public void Parse_UnsetOrEmpty_IsEmpty(string? value)
    {
        Assert.Empty(new GatewaysOptions { EnabledProviderTypes = value }.ParseEnabledProviderTypes());
    }

    [Fact]
    public void Parse_TrimsWhitespace_DropsEmptyEntries_AndDeduplicatesIgnoringCase()
    {
        var options = new GatewaysOptions { EnabledProviderTypes = " anthropic-api-key ,api-key,, API-KEY " };

        Assert.Equal(["anthropic-api-key", "api-key"], options.ParseEnabledProviderTypes());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Policy_Unset_EnablesEveryType(string? value)
    {
        var policy = Policy(value);

        Assert.True(policy.IsEnabled("anthropic-subscription"));
        Assert.True(policy.IsEnabled("api-key"));
        Assert.True(policy.IsEnabled("not-registered"));
    }

    [Fact]
    public void Policy_List_EnablesOnlyListedTypes_IgnoringCase()
    {
        var policy = Policy(" Anthropic-API-Key , api-key");

        Assert.True(policy.IsEnabled("anthropic-api-key"));
        Assert.True(policy.IsEnabled("API-KEY"));
        Assert.False(policy.IsEnabled("anthropic-subscription"));
    }

    [Fact]
    public void Policy_All_ListsEveryRegisteredTypeInTheStableOrderWithItsFlag()
    {
        var all = Policy("anthropic-api-key,api-key").All;

        Assert.Equal(
            [
                new ProviderTypeSetting("anthropic-subscription", false),
                new ProviderTypeSetting("anthropic-api-key", true),
                new ProviderTypeSetting("api-key", true),
            ],
            all);
    }

    [Fact]
    public void Policy_All_PutsUnknownRegisteredTypesLastAlphabetically_AndSkipsBlankOnes()
    {
        IGatewayProvider[] providers = [Provider("zeta"), Provider(""), Provider("api-key"), Provider("alpha"), Provider("API-KEY")];
        var policy = new ProviderTypePolicy(Options.Create(new GatewaysOptions()), providers);

        Assert.Equal(["api-key", "alpha", "zeta"], policy.All.Select(setting => setting.ProviderType));
    }

    [Fact]
    public void ActivityRule_ActiveOnlyWhenSwitchOnAndTypeEnabled()
    {
        var policy = Policy("api-key");

        Assert.Equal(GatewayActivity.Active, policy.ActivityOf(Gateway("api-key")));
        Assert.Equal(GatewayActivity.TurnedOff, policy.ActivityOf(Gateway("api-key", enabled: false)));
        Assert.Equal(GatewayActivity.ProviderTypeDisabled, policy.ActivityOf(Gateway("anthropic-subscription")));
        Assert.Equal(GatewayActivity.ProviderTypeDisabled, policy.ActivityOf(Gateway("anthropic-subscription", enabled: false)));
        Assert.True(policy.IsActive(Gateway("api-key")));
        Assert.False(policy.IsActive(Gateway("api-key", enabled: false)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("anthropic-api-key, API-KEY")]
    public void Validator_KnownOrUnsetNames_Succeed(string? value)
    {
        var result = new GatewaysOptionsValidator(RegisteredProviders)
            .Validate(Options.DefaultName, new GatewaysOptions { EnabledProviderTypes = value });

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validator_UnknownName_FailsListingTheKnownTypes()
    {
        var result = new GatewaysOptionsValidator(RegisteredProviders)
            .Validate(Options.DefaultName, new GatewaysOptions { EnabledProviderTypes = "api-key, openai" });

        Assert.True(result.Failed);
        Assert.Contains("Gateways:EnabledProviderTypes", result.FailureMessage);
        Assert.Contains("'openai'", result.FailureMessage);
        Assert.Contains("'anthropic-subscription', 'anthropic-api-key', 'api-key'", result.FailureMessage);
    }
}
