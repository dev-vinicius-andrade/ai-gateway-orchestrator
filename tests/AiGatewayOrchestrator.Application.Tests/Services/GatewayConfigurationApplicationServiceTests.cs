using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services;

public sealed class GatewayConfigurationApplicationServiceTests
{
    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly List<IGatewayProvider> _providers = [];

    private GatewayConfigurationApplicationService CreateSut() => new(_repository, _providers);

    private static GatewayConfiguration CreateEntity(
        Guid? id = null,
        string name = "test-config",
        string providerType = "openai") =>
        GatewayConfiguration.Rehydrate(
            id ?? Guid.CreateVersion7(),
            name,
            providerType,
            Priority.From(1),
            "gpt-4",
            EffortLevel.Medium,
            false,
            new Dictionary<string, string>(),
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);

    [Fact]
    public async Task CreateAsync_MapsToEntityAndReturnsResponse()
    {
        var request = new CreateGatewayConfigurationRequest
        {
            Name = "my-config",
            ProviderType = "openai",
            Priority = 1,
            ModelId = "gpt-4",
            EffortLevel = "medium",
            UltraMode = false,
            Credentials = new Dictionary<string, string> { ["key"] = "value" },
        };
        GatewayConfiguration? capturedEntity = null;
        _repository.AddAsync(Arg.Any<GatewayConfiguration>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                capturedEntity = callInfo.ArgAt<GatewayConfiguration>(0);
                return capturedEntity;
            });

        var result = await CreateSut().CreateAsync(request);

        Assert.NotNull(capturedEntity);
        Assert.Equal("my-config", capturedEntity!.Name);
        Assert.Equal("openai", capturedEntity.ProviderType);
        Assert.Equal("my-config", result.Name);
        Assert.Equal("openai", result.ProviderType);
        Assert.Equal(1, result.Priority);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsMappedResponse()
    {
        var entity = CreateEntity();
        _repository.GetByIdAsync(entity.Id, Arg.Any<CancellationToken>())
            .Returns(entity);

        var result = await CreateSut().GetByIdAsync(entity.Id);

        Assert.Equal(entity.Id, result.Id);
        Assert.Equal(entity.Name, result.Name);
        Assert.Equal(entity.ProviderType, result.ProviderType);
    }

    [Fact]
    public async Task GetByIdAsync_ThrowsWhenNotFound()
    {
        var id = Guid.NewGuid();
        _repository.GetByIdAsync(id, Arg.Any<CancellationToken>())
            .Returns((GatewayConfiguration?)null);

        await Assert.ThrowsAsync<GatewayNotFoundException>(
            () => CreateSut().GetByIdAsync(id));
    }

    [Fact]
    public async Task GetAllAsync_ReturnsAllMappedResponses()
    {
        var entities = new List<GatewayConfiguration>
        {
            CreateEntity(name: "config-1"),
            CreateEntity(name: "config-2"),
        };
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>())
            .Returns(entities);

        var results = await CreateSut().GetAllAsync();

        Assert.Equal(2, results.Count);
        Assert.Equal("config-1", results[0].Name);
        Assert.Equal("config-2", results[1].Name);
    }

    [Fact]
    public async Task UpdateAsync_AppliesOnlyNonNullFields()
    {
        var entity = CreateEntity();
        _repository.GetByIdAsync(entity.Id, Arg.Any<CancellationToken>())
            .Returns(entity);
        _repository.UpdateAsync(Arg.Any<GatewayConfiguration>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        var request = new UpdateGatewayConfigurationRequest
        {
            ModelId = "gpt-4-turbo",
        };

        var result = await CreateSut().UpdateAsync(entity.Id, request);

        Assert.Equal("gpt-4-turbo", result.ModelId);
        Assert.Equal(entity.Name, result.Name); // unchanged
        await _repository.Received(1).UpdateAsync(entity, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_AppliesPriorityUpdate()
    {
        var entity = CreateEntity();
        _repository.GetByIdAsync(entity.Id, Arg.Any<CancellationToken>())
            .Returns(entity);
        _repository.UpdateAsync(Arg.Any<GatewayConfiguration>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        var request = new UpdateGatewayConfigurationRequest { Priority = 5 };

        var result = await CreateSut().UpdateAsync(entity.Id, request);

        Assert.Equal(5, result.Priority);
    }

    [Fact]
    public async Task DeleteAsync_DelegatesToRepository()
    {
        var id = Guid.NewGuid();
        _repository.DeleteAsync(id, Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        await CreateSut().DeleteAsync(id);

        await _repository.Received(1).DeleteAsync(id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListModelsAsync_ReturnsMappedModels()
    {
        var models = new List<ModelInfo>
        {
            new("gpt-4", "GPT-4", true),
            new("gpt-3.5", "GPT-3.5 Turbo", false),
        };
        var provider = Substitute.For<IGatewayProvider>();
        provider.CanHandle("openai").Returns(true);
        provider.ListModelsAsync(null, Arg.Any<CancellationToken>())
            .Returns(models);
        _providers.Add(provider);

        var results = await CreateSut().ListModelsAsync("openai");

        Assert.Equal(2, results.Count);
        Assert.Equal("gpt-4", results[0].Id);
        Assert.True(results[0].SupportsUltraMode);
        Assert.False(results[1].SupportsUltraMode);
    }

    [Fact]
    public async Task ListGatewayModelsAsync_AsksProviderWithStoredCredentials()
    {
        var credentials = new Dictionary<string, string> { ["apiKey"] = "stored-key" };
        var entity = GatewayConfiguration.Rehydrate(
            Guid.CreateVersion7(), "cfg", "openai", Priority.From(1), "gpt-4", EffortLevel.Medium, false,
            credentials, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        _repository.GetByIdAsync(entity.Id, Arg.Any<CancellationToken>()).Returns(entity);
        var provider = Substitute.For<IGatewayProvider>();
        provider.CanHandle("openai").Returns(true);
        provider.ListModelsAsync(credentials, Arg.Any<CancellationToken>())
            .Returns([new ModelInfo("gpt-4", "GPT-4", false)]);
        _providers.Add(provider);

        var results = await CreateSut().ListGatewayModelsAsync(entity.Id);

        Assert.Equal("gpt-4", Assert.Single(results).Id);
        await provider.DidNotReceive().ListModelsAsync(null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListGatewayModelsAsync_ThrowsGatewayNotFoundForUnknownId()
    {
        var id = Guid.NewGuid();
        _repository.GetByIdAsync(id, Arg.Any<CancellationToken>()).Returns((GatewayConfiguration?)null);

        await Assert.ThrowsAsync<GatewayNotFoundException>(() => CreateSut().ListGatewayModelsAsync(id));
    }

    [Fact]
    public async Task ListGatewayModelsAsync_ThrowsWhenNoProviderHandlesTheType()
    {
        var entity = CreateEntity(providerType: "nonexistent");
        _repository.GetByIdAsync(entity.Id, Arg.Any<CancellationToken>()).Returns(entity);

        await Assert.ThrowsAsync<NoGatewayProviderFoundException>(() => CreateSut().ListGatewayModelsAsync(entity.Id));
    }

    [Fact]
    public async Task ListModelsAsync_ThrowsWhenNoProviderFound()
    {
        await Assert.ThrowsAsync<NoGatewayProviderFoundException>(
            () => CreateSut().ListModelsAsync("nonexistent"));
    }

    [Fact]
    public async Task CreateAsync_ForwardsCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        var token = cts.Token;
        var request = new CreateGatewayConfigurationRequest
        {
            Name = "test",
            ProviderType = "openai",
            Priority = 1,
            ModelId = "gpt-4",
        };
        _repository.AddAsync(Arg.Any<GatewayConfiguration>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.ArgAt<GatewayConfiguration>(0));

        await CreateSut().CreateAsync(request, token);

        await _repository.Received(1).AddAsync(Arg.Any<GatewayConfiguration>(), token);
    }
}