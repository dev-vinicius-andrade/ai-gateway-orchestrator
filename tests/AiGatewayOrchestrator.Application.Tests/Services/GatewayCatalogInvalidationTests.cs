using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Application.Tests.Services.Health;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services;

/// <summary>Every gateway write of <see cref="GatewayConfigurationApplicationService"/> drops the cached model catalog.</summary>
public sealed class GatewayCatalogInvalidationTests
{
    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly IModelCatalogCache _cache = Substitute.For<IModelCatalogCache>();
    private readonly List<IGatewayProvider> _providers = [];
    private readonly GatewayConfiguration _stored;

    public GatewayCatalogInvalidationTests()
    {
        AddProvider("api-key");
        AddProvider("anthropic-api-key");
        _stored = GatewayConfiguration.Create(
            "ghost-cli", "api-key", Priority.From(1), "m", EffortLevel.Medium, ultraMode: false,
            new Dictionary<string, string> { ["baseUrl"] = "https://ghost.example", ["apiKey"] = "k" });
        _repository.GetByIdAsync(_stored.Id, Arg.Any<CancellationToken>()).Returns(_stored);
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>()).Returns([_stored]);
        _repository.AddAsync(Arg.Any<GatewayConfiguration>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.ArgAt<GatewayConfiguration>(0));
    }

    private GatewayConfigurationApplicationService CreateSut() =>
        new(_repository, _providers, TestProviderTypePolicies.Create(providers: _providers), _cache, TestHealthTrackers.AllUp());

    private void AddProvider(string providerType)
    {
        var provider = Substitute.For<IGatewayProvider>();
        provider.ProviderType.Returns(providerType);
        provider.CanHandle(providerType).Returns(true);
        _providers.Add(provider);
    }

    [Fact]
    public async Task CreateAsync_InvalidatesCatalog()
    {
        await CreateSut().CreateAsync(new CreateGatewayConfigurationRequest
        {
            Name = "new", ProviderType = "api-key", Priority = 2, ModelId = "m",
        });

        _cache.Received(1).Invalidate();
    }

    [Fact]
    public async Task UpdateAsync_InvalidatesCatalog()
    {
        await CreateSut().UpdateAsync(_stored.Id, new UpdateGatewayConfigurationRequest { Name = "renamed" });

        _cache.Received(1).Invalidate();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SetEnabledAsync_InvalidatesCatalog(bool enabled)
    {
        await CreateSut().SetEnabledAsync(_stored.Id, enabled);

        _cache.Received(1).Invalidate();
    }

    [Fact]
    public async Task DeleteAsync_InvalidatesCatalogAfterDeleting()
    {
        _repository.DeleteAsync(_stored.Id, Arg.Any<CancellationToken>())
            .Returns(_ => { _cache.DidNotReceive().Invalidate(); return Task.CompletedTask; });

        await CreateSut().DeleteAsync(_stored.Id);

        _cache.Received(1).Invalidate();
    }

    [Fact]
    public async Task CreateClaudeCodeCopyAsync_InvalidatesCatalog()
    {
        await CreateSut().CreateClaudeCodeCopyAsync(_stored.Id);

        _cache.Received(1).Invalidate();
    }

    [Fact]
    public async Task FailedWrite_DoesNotInvalidateCatalog()
    {
        await Assert.ThrowsAsync<GatewayNotFoundException>(() => CreateSut().SetEnabledAsync(Guid.NewGuid(), true));

        _cache.DidNotReceive().Invalidate();
    }

    [Fact]
    public async Task Reads_DoNotInvalidateCatalog()
    {
        await CreateSut().GetAllAsync();
        await CreateSut().GetByIdAsync(_stored.Id);

        _cache.DidNotReceive().Invalidate();
    }
}
