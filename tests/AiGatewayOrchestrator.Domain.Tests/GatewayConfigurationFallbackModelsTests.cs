using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Xunit;

namespace AiGatewayOrchestrator.Domain.Tests;

public sealed class GatewayConfigurationFallbackModelsTests
{
    private static readonly IReadOnlyDictionary<string, string> NoCredentials = new Dictionary<string, string>();

    private static GatewayConfiguration Create(string modelId = "primary", IEnumerable<string>? fallbackModelIds = null) =>
        GatewayConfiguration.Create("Gateway", "api-key", Priority.From(1), modelId, EffortLevel.Medium, false, NoCredentials, fallbackModelIds: fallbackModelIds);

    [Fact]
    public void Create_WithoutFallbacks_HasAnEmptyListAndOnlyThePrimaryModel()
    {
        var configuration = Create();

        Assert.Empty(configuration.FallbackModelIds);
        Assert.Equal(["primary"], configuration.Models);
    }

    [Fact]
    public void Create_WithFallbacks_KeepsTheirOrder_PrimaryFirstInModels()
    {
        var configuration = Create(fallbackModelIds: ["second", "third"]);

        Assert.Equal(["second", "third"], configuration.FallbackModelIds);
        Assert.Equal(["primary", "second", "third"], configuration.Models);
    }

    [Fact]
    public void Create_TrimsEveryFallback()
    {
        var configuration = Create(fallbackModelIds: ["  second ", "\tthird"]);

        Assert.Equal(["second", "third"], configuration.FallbackModelIds);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Create_BlankFallback_Throws(string? fallback)
    {
        var exception = Assert.Throws<InvalidGatewayConfigurationException>(() => Create(fallbackModelIds: ["ok", fallback!]));

        Assert.Contains("fallbackModelIds", exception.Message);
    }

    [Fact]
    public void Create_FallbackAtMaxLength_Succeeds_AndOverIt_Throws()
    {
        var atMax = new string('m', GatewayConfiguration.MaxModelIdLength);

        Assert.Equal([atMax], Create(fallbackModelIds: [atMax]).FallbackModelIds);
        var exception = Assert.Throws<InvalidGatewayConfigurationException>(() => Create(fallbackModelIds: [atMax + "m"]));
        Assert.Contains($"at most {GatewayConfiguration.MaxModelIdLength} characters", exception.Message);
    }

    [Fact]
    public void Create_LengthIsCheckedAfterTrimming()
    {
        var atMax = new string('m', GatewayConfiguration.MaxModelIdLength);

        Assert.Equal([atMax], Create(fallbackModelIds: [$"  {atMax}  "]).FallbackModelIds);
    }

    [Fact]
    public void Create_TenFallbacks_Succeeds_AndElevenThrow()
    {
        var ten = Enumerable.Range(1, GatewayConfiguration.MaxFallbackModels).Select(index => $"model-{index}").ToList();

        Assert.Equal(10, Create(fallbackModelIds: ten).FallbackModelIds.Count);
        var exception = Assert.Throws<InvalidGatewayConfigurationException>(() => Create(fallbackModelIds: [.. ten, "model-11"]));
        Assert.Contains("at most 10 models", exception.Message);
    }

    [Theory]
    [InlineData("second", "second")]
    [InlineData("second", "SECOND")]
    [InlineData("second", " second ")]
    public void Create_DuplicateFallback_IgnoringCaseAndSpaces_Throws(string first, string duplicate)
    {
        var exception = Assert.Throws<InvalidGatewayConfigurationException>(() => Create(fallbackModelIds: [first, duplicate]));

        Assert.Contains("more than once", exception.Message);
    }

    [Theory]
    [InlineData("primary")]
    [InlineData("PRIMARY")]
    [InlineData(" primary ")]
    public void Create_FallbackEqualToThePrimaryModel_Throws(string fallback)
    {
        var exception = Assert.Throws<InvalidGatewayConfigurationException>(() => Create(fallbackModelIds: ["other", fallback]));

        Assert.Contains("primary model", exception.Message);
    }

    [Fact]
    public void Rehydrate_TakesTheStoredFallbacks_DefaultingToEmpty()
    {
        var now = DateTimeOffset.UtcNow;

        var withFallbacks = GatewayConfiguration.Rehydrate(
            Guid.NewGuid(), "g", "api-key", Priority.From(1), "primary", EffortLevel.Low, false, NoCredentials, now, now, fallbackModelIds: ["a", "b"]);
        var without = GatewayConfiguration.Rehydrate(
            Guid.NewGuid(), "g", "api-key", Priority.From(1), "primary", EffortLevel.Low, false, NoCredentials, now, now);

        Assert.Equal(["primary", "a", "b"], withFallbacks.Models);
        Assert.Empty(without.FallbackModelIds);
    }

    [Fact]
    public void UpdateFallbackModels_ReplacesTheList_AndTouchesUpdatedAt()
    {
        var configuration = Create(fallbackModelIds: ["old"]);
        var before = configuration.UpdatedAt;

        configuration.UpdateFallbackModels([" new-1 ", "new-2"]);

        Assert.Equal(["new-1", "new-2"], configuration.FallbackModelIds);
        Assert.True(configuration.UpdatedAt >= before);
    }

    [Fact]
    public void UpdateFallbackModels_EmptyList_ClearsThem()
    {
        var configuration = Create(fallbackModelIds: ["old"]);

        configuration.UpdateFallbackModels([]);

        Assert.Empty(configuration.FallbackModelIds);
        Assert.Equal(["primary"], configuration.Models);
    }

    [Fact]
    public void UpdateFallbackModels_Invalid_ThrowsAndKeepsTheStoredList()
    {
        var configuration = Create(fallbackModelIds: ["old"]);

        Assert.Throws<InvalidGatewayConfigurationException>(() => configuration.UpdateFallbackModels(["primary"]));
        Assert.Throws<InvalidGatewayConfigurationException>(() => configuration.UpdateFallbackModels(["a", "A"]));

        Assert.Equal(["old"], configuration.FallbackModelIds);
    }

    [Fact]
    public void UpdateFallbackModels_Null_ThrowsArgumentNullException()
    {
        var configuration = Create();

        Assert.Throws<ArgumentNullException>(() => configuration.UpdateFallbackModels(null!));
    }

    // Chosen rule: changing the primary to one of the fallbacks is refused, never silently
    // dropped from the fallbacks. ChangeModels promotes a fallback in one step.
    [Fact]
    public void UpdateModel_ToOneOfTheFallbacks_IsRefusedAndKeepsBoth()
    {
        var configuration = Create(fallbackModelIds: ["second"]);

        var exception = Assert.Throws<InvalidGatewayConfigurationException>(() => configuration.UpdateModel("Second"));

        Assert.Contains("primary model", exception.Message);
        Assert.Equal("primary", configuration.ModelId);
        Assert.Equal(["second"], configuration.FallbackModelIds);
    }

    [Fact]
    public void ChangeModels_PromotesAFallback_ValidatingAgainstTheNewPrimary()
    {
        var configuration = Create(fallbackModelIds: ["second"]);

        configuration.ChangeModels("second", ["primary"]);

        Assert.Equal(["second", "primary"], configuration.Models);
    }

    [Fact]
    public void ChangeModels_FallbackEqualToTheNewPrimary_ThrowsAndKeepsBoth()
    {
        var configuration = Create(fallbackModelIds: ["second"]);

        Assert.Throws<InvalidGatewayConfigurationException>(() => configuration.ChangeModels("third", ["third"]));

        Assert.Equal(["primary", "second"], configuration.Models);
    }

    [Fact]
    public void ChangeModels_BlankPrimary_ThrowsAndKeepsBoth()
    {
        var configuration = Create(fallbackModelIds: ["second"]);

        Assert.Throws<InvalidGatewayConfigurationException>(() => configuration.ChangeModels(" ", ["other"]));

        Assert.Equal(["primary", "second"], configuration.Models);
    }

    [Fact]
    public void RoutingAttempt_RecordsTheModelOfTheAttempt()
    {
        var configuration = Create(fallbackModelIds: ["second"]);

        Assert.Equal("second", RoutingAttempt.Success(1, configuration, "second").ModelId);
        Assert.Equal("primary", RoutingAttempt.Failure(1, configuration, "HTTP 404", "primary").ModelId);
        Assert.Null(RoutingAttempt.Failure(1, configuration, "no provider").ModelId);
    }
}
