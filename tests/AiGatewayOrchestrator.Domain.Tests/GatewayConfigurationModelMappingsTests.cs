using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Xunit;

namespace AiGatewayOrchestrator.Domain.Tests;

public sealed class GatewayConfigurationModelMappingsTests
{
    private static GatewayConfiguration Create(params ModelMapping[] modelMappings) =>
        GatewayConfiguration.Create(
            "Gateway", "api-key", Priority.From(1), "primary", EffortLevel.Medium, false, new Dictionary<string, string>(),
            fallbackModelIds: ["second"],
            modelMappings: modelMappings);

    [Fact]
    public void Create_WithoutMappings_HasAnEmptyList()
    {
        var configuration = GatewayConfiguration.Create(
            "Gateway", "api-key", Priority.From(1), "primary", EffortLevel.Medium, false, new Dictionary<string, string>());

        Assert.Empty(configuration.ModelMappings);
    }

    [Fact]
    public void Create_KeepsTheOrder_AndTrimsBothValues()
    {
        var configuration = Create(new(" haiku ", "\tsmall "), new("sonnet", "medium"));

        Assert.Equal([new ModelMapping("haiku", "small"), new ModelMapping("sonnet", "medium")], configuration.ModelMappings);
    }

    [Theory]
    [InlineData("", "small", "modelMappings.match")]
    [InlineData("  ", "small", "modelMappings.match")]
    [InlineData(null, "small", "modelMappings.match")]
    [InlineData("haiku", "", "modelMappings.modelId")]
    [InlineData("haiku", "  ", "modelMappings.modelId")]
    [InlineData("haiku", null, "modelMappings.modelId")]
    public void Create_BlankValue_Throws(string? match, string? modelId, string field)
    {
        var exception = Assert.Throws<InvalidGatewayConfigurationException>(() => Create(new ModelMapping(match!, modelId!)));

        Assert.Contains($"'{field}' must not be blank", exception.Message);
    }

    [Fact]
    public void Create_NullMapping_Throws() =>
        Assert.Throws<InvalidGatewayConfigurationException>(() => Create([null!]));

    [Fact]
    public void Create_LengthsAreCheckedAfterTrimming()
    {
        var match = new string('h', 64);
        var modelId = new string('m', GatewayConfiguration.MaxModelIdLength);

        Assert.Equal([new ModelMapping(match, modelId)], Create(new ModelMapping($" {match} ", $" {modelId} ")).ModelMappings);
        Assert.Contains("at most 64 characters", Assert.Throws<InvalidGatewayConfigurationException>(() => Create(new ModelMapping(match + "h", "small"))).Message);
        Assert.Contains("at most 256 characters", Assert.Throws<InvalidGatewayConfigurationException>(() => Create(new ModelMapping("haiku", modelId + "m"))).Message);
    }

    [Fact]
    public void Create_TenMappings_Succeeds_AndElevenThrow()
    {
        var eleven = Enumerable.Range(1, 11).Select(index => new ModelMapping($"match-{index}", "small")).ToArray();

        Assert.Equal(10, Create(eleven[..10]).ModelMappings.Count);
        Assert.Contains("at most 10", Assert.Throws<InvalidGatewayConfigurationException>(() => Create(eleven)).Message);
    }

    [Fact]
    public void Create_RepeatedMatch_IgnoringCaseAndSpaces_Throws()
    {
        var exception = Assert.Throws<InvalidGatewayConfigurationException>(() => Create(new("haiku", "a"), new(" HAIKU", "b")));

        Assert.Contains("more than once", exception.Message);
    }

    [Fact]
    public void Create_MappedModelMayBeThePrimaryOrAFallback_AndRepeat() =>
        Assert.Equal(3, Create(new("a", "primary"), new("b", "second"), new("c", "second")).ModelMappings.Count);

    [Fact]
    public void UpdateModelMappings_ReplacesAndClears()
    {
        var configuration = Create(new ModelMapping("haiku", "small"));
        var before = configuration.UpdatedAt;

        configuration.UpdateModelMappings([new(" opus ", "large")]);
        Assert.Equal([new ModelMapping("opus", "large")], configuration.ModelMappings);
        Assert.True(configuration.UpdatedAt >= before);

        configuration.UpdateModelMappings([]);
        Assert.Empty(configuration.ModelMappings);
    }

    [Fact]
    public void UpdateModelMappings_Invalid_ThrowsAndKeepsTheStoredList()
    {
        var configuration = Create(new ModelMapping("haiku", "small"));

        Assert.Throws<InvalidGatewayConfigurationException>(() => configuration.UpdateModelMappings([new("x", "a"), new("X", "b")]));

        Assert.Equal([new ModelMapping("haiku", "small")], configuration.ModelMappings);
    }

    [Fact]
    public void Rehydrate_RestoresTheMappings()
    {
        var now = DateTimeOffset.UtcNow;

        var configuration = GatewayConfiguration.Rehydrate(
            Guid.NewGuid(), "Gateway", "api-key", Priority.From(1), "primary", EffortLevel.Medium, false, new Dictionary<string, string>(), now, now,
            modelMappings: [new("haiku", "small")]);

        Assert.Equal([new ModelMapping("haiku", "small")], configuration.ModelMappings);
    }

    [Theory]
    [InlineData("claude-haiku-4-5", "small")]
    [InlineData("CLAUDE-HAIKU-4-5", "small")]
    [InlineData("haiku", "small")]
    [InlineData("claude-opus-5-5", null)]
    [InlineData("hai", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void MappedModelFor_MatchesACaseInsensitiveSubstringOfTheRequestedModel(string? requestedModel, string? expected) =>
        Assert.Equal(expected, Create(new ModelMapping("Haiku", "small")).MappedModelFor(requestedModel));

    [Fact]
    public void MappedModelFor_FirstMatchWins() =>
        Assert.Equal("first", Create(new("claude", "first"), new("haiku", "second")).MappedModelFor("claude-haiku-4-5"));

    [Theory]
    [InlineData("small", new[] { "small", "primary", "second" })]
    [InlineData("PRIMARY", new[] { "PRIMARY", "second" })]
    [InlineData("second", new[] { "second", "primary" })]
    public void ModelsFor_PutsTheMappedModelFirst_WithoutRepeatingIt(string mapped, string[] expected) =>
        Assert.Equal(expected, Create(new ModelMapping("haiku", mapped)).ModelsFor("claude-haiku-4-5"));

    [Fact]
    public void ModelsFor_WithoutAMatch_IsThePrimaryThenTheFallbacks() =>
        Assert.Equal(["primary", "second"], Create(new ModelMapping("haiku", "small")).ModelsFor("claude-opus-5-5"));
}
