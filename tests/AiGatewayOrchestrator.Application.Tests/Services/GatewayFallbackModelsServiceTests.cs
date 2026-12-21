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

public sealed class GatewayFallbackModelsServiceTests
{
    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly List<IGatewayProvider> _providers = [];

    public GatewayFallbackModelsServiceTests()
    {
        var provider = Substitute.For<IGatewayProvider>();
        provider.ProviderType.Returns("openai");
        provider.CanHandle("openai").Returns(true);
        _providers.Add(provider);
        _repository.AddAsync(Arg.Any<GatewayConfiguration>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.ArgAt<GatewayConfiguration>(0));
    }

    private GatewayConfigurationApplicationService CreateSut() =>
        new(
            _repository,
            _providers,
            TestProviderTypePolicies.Create(null, _providers),
            Substitute.For<IModelCatalogCache>(),
            TestHealthTrackers.Create(new InMemoryGatewayHealthRepository(), _repository, new RecordingEventRecorder(), TimeProvider.System));

    private static CreateGatewayConfigurationRequest CreateRequest(List<string>? fallbackModelIds) => new()
    {
        Name = "gateway",
        ProviderType = "openai",
        Priority = 1,
        ModelId = "primary",
        FallbackModelIds = fallbackModelIds,
    };

    private GatewayConfiguration Store(params string[] fallbackModelIds)
    {
        var entity = GatewayConfiguration.Create(
            "gateway", "openai", Priority.From(1), "primary", EffortLevel.Medium, false, new Dictionary<string, string>(), fallbackModelIds: fallbackModelIds);
        _repository.GetByIdAsync(entity.Id, Arg.Any<CancellationToken>()).Returns(entity);
        return entity;
    }

    [Fact]
    public async Task CreateAsync_WithFallbacks_StoresThemTrimmedInOrder_AndReturnsThem()
    {
        var response = await CreateSut().CreateAsync(CreateRequest([" second ", "third"]));

        await _repository.Received(1).AddAsync(
            Arg.Is<GatewayConfiguration>(entity => entity.FallbackModelIds.SequenceEqual(new[] { "second", "third" })),
            Arg.Any<CancellationToken>());
        Assert.Equal(["second", "third"], response.FallbackModelIds);
    }

    [Fact]
    public async Task CreateAsync_NullFallbacks_MeansNone()
    {
        var response = await CreateSut().CreateAsync(CreateRequest(null));

        Assert.Empty(response.FallbackModelIds);
    }

    [Fact]
    public async Task CreateAsync_InvalidFallbacks_AreRefusedAndNothingIsSaved()
    {
        await Assert.ThrowsAsync<InvalidGatewayConfigurationException>(() => CreateSut().CreateAsync(CreateRequest(["primary"])));

        await _repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task UpdateAsync_NullFallbacks_KeepsTheStoredList()
    {
        var entity = Store("second");

        var response = await CreateSut().UpdateAsync(entity.Id, new UpdateGatewayConfigurationRequest { Name = "renamed" });

        Assert.Equal(["second"], response.FallbackModelIds);
        Assert.Equal(["second"], entity.FallbackModelIds);
    }

    [Fact]
    public async Task UpdateAsync_EmptyFallbacks_ClearsThem()
    {
        var entity = Store("second");

        var response = await CreateSut().UpdateAsync(entity.Id, new UpdateGatewayConfigurationRequest { FallbackModelIds = [] });

        Assert.Empty(response.FallbackModelIds);
        await _repository.Received(1).UpdateAsync(entity, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_NewFallbacks_ReplaceTheStoredList()
    {
        var entity = Store("second");

        var response = await CreateSut().UpdateAsync(entity.Id, new UpdateGatewayConfigurationRequest { FallbackModelIds = ["x", "y"] });

        Assert.Equal(["x", "y"], response.FallbackModelIds);
    }

    [Fact]
    public async Task UpdateAsync_PromotingAFallbackInOneRequest_ValidatesAgainstTheFinalPrimary()
    {
        var entity = Store("second");

        var response = await CreateSut().UpdateAsync(
            entity.Id,
            new UpdateGatewayConfigurationRequest { ModelId = "second", FallbackModelIds = ["primary"] });

        Assert.Equal("second", response.ModelId);
        Assert.Equal(["primary"], response.FallbackModelIds);
    }

    [Fact]
    public async Task UpdateAsync_ModelIdAlreadyAFallback_WithoutNewFallbacks_IsRefusedAndNotSaved()
    {
        var entity = Store("second");

        await Assert.ThrowsAsync<InvalidGatewayConfigurationException>(() =>
            CreateSut().UpdateAsync(entity.Id, new UpdateGatewayConfigurationRequest { ModelId = "second" }));

        await _repository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
        Assert.Equal("primary", entity.ModelId);
    }

    [Fact]
    public async Task UpdateAsync_FallbackEqualToTheNewPrimary_IsRefused()
    {
        var entity = Store();

        await Assert.ThrowsAsync<InvalidGatewayConfigurationException>(() =>
            CreateSut().UpdateAsync(entity.Id, new UpdateGatewayConfigurationRequest { ModelId = "new", FallbackModelIds = ["NEW"] }));

        await _repository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsTheFallbacks()
    {
        var entity = Store("second", "third");

        var response = await CreateSut().GetByIdAsync(entity.Id);

        Assert.Equal(["second", "third"], response.FallbackModelIds);
    }

    [Fact]
    public async Task CreateClaudeCodeCopyAsync_CopiesTheFallbacks()
    {
        var copyProvider = Substitute.For<IGatewayProvider>();
        copyProvider.ProviderType.Returns("anthropic-api-key");
        copyProvider.CanHandle("anthropic-api-key").Returns(true);
        _providers.Add(copyProvider);
        var source = GatewayConfiguration.Create(
            "ghost", "api-key", Priority.From(1), "primary", EffortLevel.Medium, false,
            new Dictionary<string, string> { ["baseUrl"] = "https://ghost.example", ["apiKey"] = "k" },
            fallbackModelIds: ["second"]);
        _repository.GetByIdAsync(source.Id, Arg.Any<CancellationToken>()).Returns(source);
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>()).Returns(new List<GatewayConfiguration> { source });

        var copy = await CreateSut().CreateClaudeCodeCopyAsync(source.Id);

        Assert.Equal("primary", copy.ModelId);
        Assert.Equal(["second"], copy.FallbackModelIds);
    }

    [Fact]
    public void Response_SerializesFallbacksAsCamelCase()
    {
        var response = new GatewayConfigurationResponse { FallbackModelIds = ["a"] };

        var json = JsonSerializer.Serialize(response, JsonSerializerOptions.Web);

        Assert.Contains("\"fallbackModelIds\":[\"a\"]", json);
    }

    [Fact]
    public void Requests_ReadCamelCaseFallbacks_NullWhenOmitted()
    {
        var update = JsonSerializer.Deserialize<UpdateGatewayConfigurationRequest>("""{"fallbackModelIds":[]}""", JsonSerializerOptions.Web)!;
        var omitted = JsonSerializer.Deserialize<UpdateGatewayConfigurationRequest>("""{"name":"n"}""", JsonSerializerOptions.Web)!;
        var create = JsonSerializer.Deserialize<CreateGatewayConfigurationRequest>("""{"fallbackModelIds":["a","b"]}""", JsonSerializerOptions.Web)!;

        Assert.Equal([], update.FallbackModelIds!);
        Assert.Null(omitted.FallbackModelIds);
        Assert.Equal(["a", "b"], create.FallbackModelIds!);
    }

    [Fact]
    public void RoutingAttemptResponse_MapsTheModel()
    {
        var entity = Store();

        var response = (RoutingAttemptResponse)RoutingAttempt.Failure(1, entity, "HTTP 404", "primary");

        Assert.Equal("primary", response.ModelId);
        Assert.Contains("\"modelId\":\"primary\"", JsonSerializer.Serialize(response, JsonSerializerOptions.Web));
    }
}
