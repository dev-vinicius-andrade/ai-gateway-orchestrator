using System.Text.Json;
using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Application.Tests.Services.Health;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services;

public sealed class GatewayModelMappingsServiceTests
{
    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly List<IGatewayProvider> _providers = [Provider("api-key"), Provider("anthropic-api-key")];

    public GatewayModelMappingsServiceTests() =>
        _repository.AddAsync(Arg.Any<GatewayConfiguration>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.ArgAt<GatewayConfiguration>(0));

    private static IGatewayProvider Provider(string providerType)
    {
        var provider = Substitute.For<IGatewayProvider>();
        provider.ProviderType.Returns(providerType);
        provider.CanHandle(providerType).Returns(true);
        return provider;
    }

    private GatewayConfigurationApplicationService CreateSut() =>
        new(
            _repository,
            _providers,
            TestProviderTypePolicies.Create(null, _providers),
            Substitute.For<IModelCatalogCache>(),
            TestHealthTrackers.Create(new InMemoryGatewayHealthRepository(), _repository, new RecordingEventRecorder(), TimeProvider.System));

    private static CreateGatewayConfigurationRequest CreateRequest(List<ModelMappingRequest>? modelMappings) => new()
    {
        Name = "gateway",
        ProviderType = "api-key",
        Priority = 1,
        ModelId = "primary",
        ModelMappings = modelMappings,
    };

    private static ModelMappingRequest Mapping(string? match, string? modelId) => new() { Match = match, ModelId = modelId };

    private static IEnumerable<(string, string)> PairsOf(GatewayConfigurationResponse response) =>
        response.ModelMappings.Select(mapping => (mapping.Match, mapping.ModelId));

    private GatewayConfiguration Store(params ModelMapping[] modelMappings)
    {
        var entity = GatewayConfiguration.Create(
            "gateway", "api-key", Priority.From(1), "primary", EffortLevel.Medium, false,
            new Dictionary<string, string> { ["baseUrl"] = "https://ghost.example", ["apiKey"] = "k" },
            modelMappings: modelMappings);
        _repository.GetByIdAsync(entity.Id, Arg.Any<CancellationToken>()).Returns(entity);
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>()).Returns(new List<GatewayConfiguration> { entity });
        return entity;
    }

    [Fact]
    public async Task CreateAsync_StoresTheMappingsTrimmedInOrder_AndReturnsThem()
    {
        var response = await CreateSut().CreateAsync(CreateRequest([Mapping(" haiku ", " small "), Mapping("sonnet", "medium")]));

        await _repository.Received(1).AddAsync(
            Arg.Is<GatewayConfiguration>(entity => entity.ModelMappings.SequenceEqual(new[] { new ModelMapping("haiku", "small"), new ModelMapping("sonnet", "medium") })),
            Arg.Any<CancellationToken>());
        Assert.Equal([("haiku", "small"), ("sonnet", "medium")], PairsOf(response));
    }

    [Fact]
    public async Task CreateAsync_NullMappings_MeansNone()
    {
        var response = await CreateSut().CreateAsync(CreateRequest(null));

        Assert.Empty(response.ModelMappings);
    }

    [Theory]
    [InlineData(null, "small")]
    [InlineData("haiku", null)]
    public async Task CreateAsync_MissingValue_IsRefusedAndNothingIsSaved(string? match, string? modelId)
    {
        await Assert.ThrowsAsync<InvalidGatewayConfigurationException>(() => CreateSut().CreateAsync(CreateRequest([Mapping(match, modelId)])));

        await _repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task CreateAsync_NullEntry_IsRefused() =>
        await Assert.ThrowsAsync<InvalidGatewayConfigurationException>(() => CreateSut().CreateAsync(CreateRequest([null!])));

    [Fact]
    public async Task UpdateAsync_NullMappings_KeepsTheStoredList()
    {
        var entity = Store(new ModelMapping("haiku", "small"));

        var response = await CreateSut().UpdateAsync(entity.Id, new UpdateGatewayConfigurationRequest { Name = "renamed" });

        Assert.Equal([("haiku", "small")], PairsOf(response));
    }

    [Fact]
    public async Task UpdateAsync_EmptyMappings_ClearsThem()
    {
        var entity = Store(new ModelMapping("haiku", "small"));

        var response = await CreateSut().UpdateAsync(entity.Id, new UpdateGatewayConfigurationRequest { ModelMappings = [] });

        Assert.Empty(response.ModelMappings);
        await _repository.Received(1).UpdateAsync(entity, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_NewMappings_ReplaceTheStoredList()
    {
        var entity = Store(new ModelMapping("haiku", "small"));

        var response = await CreateSut().UpdateAsync(entity.Id, new UpdateGatewayConfigurationRequest { ModelMappings = [Mapping("opus", "primary")] });

        Assert.Equal([("opus", "primary")], PairsOf(response));
    }

    [Fact]
    public async Task UpdateAsync_InvalidMappings_AreRefusedAndNotSaved()
    {
        var entity = Store(new ModelMapping("haiku", "small"));

        await Assert.ThrowsAsync<InvalidGatewayConfigurationException>(() =>
            CreateSut().UpdateAsync(entity.Id, new UpdateGatewayConfigurationRequest { ModelMappings = [Mapping("a", "x"), Mapping("A", "y")] }));

        await _repository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    [Fact]
    public async Task CreateClaudeCodeCopyAsync_CopiesTheMappings()
    {
        var source = Store(new ModelMapping("haiku", "small"), new ModelMapping("sonnet", "medium"));

        var copy = await CreateSut().CreateClaudeCodeCopyAsync(source.Id);

        Assert.Equal([("haiku", "small"), ("sonnet", "medium")], PairsOf(copy));
    }

    [Fact]
    public void Response_SerializesMappingsAsCamelCase_AndAnEmptyArrayWhenThereAreNone()
    {
        var mapped = new GatewayConfigurationResponse { ModelMappings = [new ModelMapping("haiku", "small")] };

        Assert.Contains("\"modelMappings\":[{\"match\":\"haiku\",\"modelId\":\"small\"}]", JsonSerializer.Serialize(mapped, JsonSerializerOptions.Web));
        Assert.Contains("\"modelMappings\":[]", JsonSerializer.Serialize(new GatewayConfigurationResponse(), JsonSerializerOptions.Web));
    }
}
