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

public sealed class GatewayRoutingStatusServiceTests
{
    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly List<IGatewayProvider> _providers = [];

    private GatewayRoutingStatusService CreateSut() => new(_repository, _providers);

    private static GatewayConfiguration CreateEntity(
        Guid? id = null,
        string providerType = "openai") =>
        GatewayConfiguration.Rehydrate(
            id ?? Guid.CreateVersion7(),
            "test-config",
            providerType,
            Priority.From(1),
            "gpt-4",
            EffortLevel.Medium,
            false,
            new Dictionary<string, string>(),
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);

    private IGatewayProvider AddProvider(string providerType, Task<IReadOnlyList<ModelInfo>> listModelsResult)
    {
        var provider = Substitute.For<IGatewayProvider>();
        provider.CanHandle(providerType).Returns(true);
        provider.ListModelsAsync(Arg.Any<CancellationToken>()).Returns(listModelsResult);
        _providers.Add(provider);
        return provider;
    }

    [Fact]
    public async Task GetStatusAsync_ReturnsReachableWhenProbeSucceeds()
    {
        var entity = CreateEntity();
        _repository.GetByIdAsync(entity.Id, Arg.Any<CancellationToken>()).Returns(entity);
        AddProvider(entity.ProviderType, Task.FromResult<IReadOnlyList<ModelInfo>>([new ModelInfo("gpt-4", "GPT-4", false)]));

        var result = await CreateSut().GetStatusAsync(entity.Id);

        Assert.Equal(entity.Id, result.GatewayId);
        Assert.Equal(entity.ProviderType, result.ProviderType);
        Assert.Equal("reachable", result.Status);
        Assert.NotNull(result.CheckedAt);
    }

    [Fact]
    public async Task GetStatusAsync_ReturnsUnreachableWhenProbeThrows()
    {
        var entity = CreateEntity();
        _repository.GetByIdAsync(entity.Id, Arg.Any<CancellationToken>()).Returns(entity);
        var provider = AddProvider(entity.ProviderType, Task.FromException<IReadOnlyList<ModelInfo>>(new HttpRequestException("boom")));

        var result = await CreateSut().GetStatusAsync(entity.Id);

        Assert.Equal("unreachable", result.Status);
        Assert.NotNull(result.CheckedAt);
        Assert.Equal(entity.Id, result.GatewayId);
        await provider.Received(1).ListModelsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetStatusAsync_ReturnsUnknownWhenNoProviderMatches()
    {
        var entity = CreateEntity(providerType: "nonexistent");
        _repository.GetByIdAsync(entity.Id, Arg.Any<CancellationToken>()).Returns(entity);

        var result = await CreateSut().GetStatusAsync(entity.Id);

        Assert.Equal("unknown", result.Status);
        Assert.Null(result.CheckedAt);
        Assert.Equal(entity.Id, result.GatewayId);
        Assert.Equal("nonexistent", result.ProviderType);
    }

    [Fact]
    public async Task GetStatusAsync_ThrowsGatewayNotFoundForUnknownId()
    {
        var id = Guid.NewGuid();
        _repository.GetByIdAsync(id, Arg.Any<CancellationToken>()).Returns((GatewayConfiguration?)null);

        await Assert.ThrowsAsync<GatewayNotFoundException>(() => CreateSut().GetStatusAsync(id));
    }

    [Fact]
    public async Task GetStatusAsync_ReturnsUnreachableWhenProbeTimesOut()
    {
        var entity = CreateEntity();
        _repository.GetByIdAsync(entity.Id, Arg.Any<CancellationToken>()).Returns(entity);
        AddProvider(entity.ProviderType, Task.FromException<IReadOnlyList<ModelInfo>>(new OperationCanceledException("timed out")));

        var result = await CreateSut().GetStatusAsync(entity.Id);

        Assert.Equal("unreachable", result.Status);
        Assert.NotNull(result.CheckedAt);
    }

    [Fact]
    public async Task GetStatusAsync_ForwardsCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        var entity = CreateEntity();
        _repository.GetByIdAsync(entity.Id, Arg.Any<CancellationToken>()).Returns(entity);
        var provider = AddProvider(entity.ProviderType, Task.FromResult<IReadOnlyList<ModelInfo>>([]));

        await CreateSut().GetStatusAsync(entity.Id, cts.Token);

        await _repository.Received(1).GetByIdAsync(entity.Id, cts.Token);
        await provider.Received(1).ListModelsAsync(cts.Token);
    }
}
