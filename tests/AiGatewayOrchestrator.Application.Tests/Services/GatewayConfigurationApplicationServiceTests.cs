using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Application.Services.Health;
using AiGatewayOrchestrator.Application.Tests.Services.Health;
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
    private readonly InMemoryGatewayHealthRepository _health = new();
    private readonly RecordingEventRecorder _events = new();
    private readonly ManualTimeProvider _clock = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));

    private GatewayHealthTracker HealthTracker() => TestHealthTrackers.Create(_health, _repository, _events, _clock);

    private string? _enabledProviderTypes;

    private GatewayConfigurationApplicationService CreateSut() =>
        new(_repository, _providers, TestProviderTypePolicies.Create(_enabledProviderTypes, _providers), Substitute.For<IModelCatalogCache>(), HealthTracker());

    private IGatewayProvider AddProvider(string providerType)
    {
        var provider = Substitute.For<IGatewayProvider>();
        provider.ProviderType.Returns(providerType);
        provider.CanHandle(providerType).Returns(true);
        _providers.Add(provider);
        return provider;
    }

    private static CreateGatewayConfigurationRequest ValidCreateRequest(string providerType = "openai") => new()
    {
        Name = "my-config",
        ProviderType = providerType,
        Priority = 1,
        ModelId = "gpt-4",
    };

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
        AddProvider("openai");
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
        AddProvider("openai");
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

    [Fact]
    public async Task CreateAsync_UnsupportedProviderType_ThrowsListingSupportedTypes_AndDoesNotSave()
    {
        AddProvider("api-key");
        AddProvider("anthropic-subscription");

        var ex = await Assert.ThrowsAsync<NoGatewayProviderFoundException>(
            () => CreateSut().CreateAsync(ValidCreateRequest(providerType: "typo-provider")));

        Assert.Contains("'typo-provider'", ex.Message);
        Assert.Contains("anthropic-subscription, api-key", ex.Message);
        await _repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task CreateAsync_BlankName_ThrowsInvalidGatewayConfiguration_AndDoesNotSave()
    {
        AddProvider("openai");
        var request = ValidCreateRequest();
        request.Name = "   ";

        await Assert.ThrowsAsync<InvalidGatewayConfigurationException>(() => CreateSut().CreateAsync(request));
        await _repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task UpdateAsync_UnsupportedStoredProviderType_StillUpdates()
    {
        var entity = CreateEntity(providerType: "legacy-type");
        _repository.GetByIdAsync(entity.Id, Arg.Any<CancellationToken>()).Returns(entity);

        var result = await CreateSut().UpdateAsync(entity.Id, new UpdateGatewayConfigurationRequest { ModelId = "m2" });

        Assert.Equal("m2", result.ModelId);
        Assert.Equal("legacy-type", result.ProviderType);
    }

    [Fact]
    public async Task UpdateAsync_Name_RenamesConfiguration()
    {
        var entity = CreateEntity(name: "old-name");
        _repository.GetByIdAsync(entity.Id, Arg.Any<CancellationToken>()).Returns(entity);

        var result = await CreateSut().UpdateAsync(entity.Id, new UpdateGatewayConfigurationRequest { Name = "new-name" });

        Assert.Equal("new-name", result.Name);
        await _repository.Received(1).UpdateAsync(Arg.Is<GatewayConfiguration>(c => c.Name == "new-name"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_BlankName_ThrowsAndDoesNotSave()
    {
        var entity = CreateEntity(name: "old-name");
        _repository.GetByIdAsync(entity.Id, Arg.Any<CancellationToken>()).Returns(entity);

        await Assert.ThrowsAsync<InvalidGatewayConfigurationException>(
            () => CreateSut().UpdateAsync(entity.Id, new UpdateGatewayConfigurationRequest { Name = "  " }));

        await _repository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    private GatewayConfiguration StoreApiKeyGateway(string name = "ghost-cli", int priority = 2)
    {
        var source = GatewayConfiguration.Create(
            name,
            "api-key",
            Priority.From(priority),
            "claude-fable-5.2",
            EffortLevel.High,
            ultraMode: true,
            new Dictionary<string, string> { ["baseUrl"] = "https://ghostcli.example", ["apiKey"] = "k-123", ["extra"] = "ignored" });
        _repository.GetByIdAsync(source.Id, Arg.Any<CancellationToken>()).Returns(source);
        return source;
    }

    private void StoreAllPriorities(params int[] priorities) =>
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>())
            .Returns(priorities.Select(priority => GatewayConfiguration.Create(
                $"gw-{priority}", "api-key", Priority.From(priority), "m", EffortLevel.Medium, ultraMode: false, new Dictionary<string, string>())).ToList());

    [Fact]
    public async Task CreateClaudeCodeCopyAsync_CreatesAnthropicApiKeyCopyLastInPriority()
    {
        AddProvider("anthropic-api-key");
        var source = StoreApiKeyGateway();
        StoreAllPriorities(1, 2, 7);
        GatewayConfiguration? added = null;
        _repository.AddAsync(Arg.Any<GatewayConfiguration>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => added = callInfo.ArgAt<GatewayConfiguration>(0));

        var response = await CreateSut().CreateClaudeCodeCopyAsync(source.Id);

        Assert.NotNull(added);
        Assert.Equal("ghost-cli (Claude Code)", added!.Name);
        Assert.Equal("anthropic-api-key", added.ProviderType);
        Assert.Equal(8, added.Priority.Value);
        Assert.Equal("claude-fable-5.2", added.ModelId);
        Assert.Equal(EffortLevel.High, added.EffortLevel);
        Assert.True(added.UltraMode);
        Assert.Equal(
            new Dictionary<string, string> { ["baseUrl"] = "https://ghostcli.example", ["apiKey"] = "k-123" },
            added.Credentials);
        Assert.NotEqual(source.Id, added.Id);
        Assert.Equal(added.Id, response.Id);
        Assert.Equal("anthropic-api-key", response.ProviderType);
    }

    [Fact]
    public async Task CreateClaudeCodeCopyAsync_LongName_IsCutToTheMaximumLength()
    {
        AddProvider("anthropic-api-key");
        var source = StoreApiKeyGateway(name: new string('n', GatewayConfiguration.MaxNameLength));
        StoreAllPriorities(2);
        GatewayConfiguration? added = null;
        _repository.AddAsync(Arg.Any<GatewayConfiguration>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => added = callInfo.ArgAt<GatewayConfiguration>(0));

        await CreateSut().CreateClaudeCodeCopyAsync(source.Id);

        Assert.Equal(GatewayConfiguration.MaxNameLength, added!.Name.Length);
        Assert.Equal(new string('n', GatewayConfiguration.MaxNameLength), added.Name);
    }

    [Theory]
    [InlineData("anthropic-api-key")]
    [InlineData("anthropic-subscription")]
    [InlineData("openai")]
    public async Task CreateClaudeCodeCopyAsync_NonApiKeySource_ThrowsAndDoesNotSave(string providerType)
    {
        AddProvider("anthropic-api-key");
        var source = CreateEntity(providerType: providerType);
        _repository.GetByIdAsync(source.Id, Arg.Any<CancellationToken>()).Returns(source);

        var ex = await Assert.ThrowsAsync<InvalidGatewayConfigurationException>(() => CreateSut().CreateClaudeCodeCopyAsync(source.Id));

        Assert.Equal("Only api-key gateways can be copied as anthropic-api-key gateways.", ex.Message);
        await _repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task CreateClaudeCodeCopyAsync_UnknownSource_ThrowsNotFound()
    {
        AddProvider("anthropic-api-key");

        await Assert.ThrowsAsync<GatewayNotFoundException>(() => CreateSut().CreateClaudeCodeCopyAsync(Guid.CreateVersion7()));

        await _repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    // ---- enabled switch and provider type flag ------------------------------------------

    private void CaptureAdds() =>
        _repository.AddAsync(Arg.Any<GatewayConfiguration>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.ArgAt<GatewayConfiguration>(0));

    private GatewayConfiguration StoreEntity(string providerType = "openai")
    {
        var entity = CreateEntity(providerType: providerType);
        _repository.GetByIdAsync(entity.Id, Arg.Any<CancellationToken>()).Returns(entity);
        return entity;
    }

    [Fact]
    public async Task CreateAsync_WithoutEnabled_CreatesAnEnabledGateway()
    {
        AddProvider("openai");
        CaptureAdds();

        var result = await CreateSut().CreateAsync(ValidCreateRequest());

        Assert.True(result.Enabled);
        Assert.True(result.ProviderTypeEnabled);
        await _repository.Received(1).AddAsync(Arg.Is<GatewayConfiguration>(c => c.Enabled), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_EnabledFalse_CreatesADisabledGateway()
    {
        AddProvider("openai");
        CaptureAdds();
        var request = ValidCreateRequest();
        request.Enabled = false;

        var result = await CreateSut().CreateAsync(request);

        Assert.False(result.Enabled);
        await _repository.Received(1).AddAsync(Arg.Is<GatewayConfiguration>(c => !c.Enabled), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_ProviderTypeDisabledInServerConfiguration_IsCreatedSwitchedOffAndReported()
    {
        AddProvider("openai");
        AddProvider("api-key");
        _enabledProviderTypes = "api-key";
        CaptureAdds();

        var result = await CreateSut().CreateAsync(ValidCreateRequest());

        Assert.False(result.Enabled);
        Assert.False(result.ProviderTypeEnabled);
    }

    [Fact]
    public async Task CreateAsync_EnabledTrueForProviderTypeDisabledInServerConfiguration_IsRefused()
    {
        AddProvider("openai");
        _enabledProviderTypes = "api-key";
        var request = ValidCreateRequest();
        request.Enabled = true;

        var error = await Assert.ThrowsAsync<InvalidGatewayConfigurationException>(() => CreateSut().CreateAsync(request));

        Assert.Contains("'openai' is disabled in the server configuration", error.Message);
        await _repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task SetEnabledAsync_TurningOnAGatewayOfADisabledProviderType_IsRefused()
    {
        _enabledProviderTypes = "api-key";
        var entity = StoreEntity("anthropic-subscription");
        entity.Disable();

        await Assert.ThrowsAsync<InvalidGatewayConfigurationException>(() => CreateSut().SetEnabledAsync(entity.Id, true));

        Assert.False(entity.Enabled);
        await _repository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    [Fact]
    public async Task UpdateAsync_TurningOnAGatewayOfADisabledProviderType_IsRefused()
    {
        _enabledProviderTypes = "api-key";
        var entity = StoreEntity("anthropic-subscription");
        entity.Disable();

        await Assert.ThrowsAsync<InvalidGatewayConfigurationException>(
            () => CreateSut().UpdateAsync(entity.Id, new UpdateGatewayConfigurationRequest { Enabled = true }));

        await _repository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task SetEnabledAsync_DisabledProviderType_AllowsTurningOffAndKeepingOn(bool stored, bool requested)
    {
        _enabledProviderTypes = "api-key";
        var entity = StoreEntity("anthropic-subscription");
        if (!stored)
            entity.Disable();

        var result = await CreateSut().SetEnabledAsync(entity.Id, requested);

        Assert.Equal(requested, result.Enabled);
    }

    [Fact]
    public async Task UpdateAsync_DisabledProviderType_OtherChangesStillSave()
    {
        _enabledProviderTypes = "api-key";
        var entity = StoreEntity("anthropic-subscription");
        entity.Disable();

        var result = await CreateSut().UpdateAsync(entity.Id, new UpdateGatewayConfigurationRequest { Name = "renamed", Enabled = false });

        Assert.Equal("renamed", result.Name);
        Assert.False(result.Enabled);
    }

    [Fact]
    public async Task UpdateAsync_WithoutEnabled_KeepsTheStoredSwitch()
    {
        var entity = StoreEntity();
        entity.Disable();

        var result = await CreateSut().UpdateAsync(entity.Id, new UpdateGatewayConfigurationRequest { Name = "renamed" });

        Assert.False(result.Enabled);
        Assert.False(entity.Enabled);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task UpdateAsync_WithEnabled_AppliesIt(bool stored, bool requested)
    {
        var entity = StoreEntity();
        if (!stored)
            entity.Disable();

        var result = await CreateSut().UpdateAsync(entity.Id, new UpdateGatewayConfigurationRequest { Enabled = requested });

        Assert.Equal(requested, result.Enabled);
        await _repository.Received(1).UpdateAsync(Arg.Is<GatewayConfiguration>(c => c.Enabled == requested), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SetEnabledAsync_SavesTheSwitchAndKeepsOtherSettings(bool enabled)
    {
        var entity = StoreEntity();
        if (enabled)
            entity.Disable();

        var result = await CreateSut().SetEnabledAsync(entity.Id, enabled);

        Assert.Equal(enabled, result.Enabled);
        Assert.Equal(entity.Name, result.Name);
        Assert.Equal(entity.ModelId, result.ModelId);
        await _repository.Received(1).UpdateAsync(Arg.Is<GatewayConfiguration>(c => c.Enabled == enabled), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetEnabledAsync_UnknownId_ThrowsNotFoundAndDoesNotSave()
    {
        await Assert.ThrowsAsync<GatewayNotFoundException>(() => CreateSut().SetEnabledAsync(Guid.CreateVersion7(), false));

        await _repository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    [Fact]
    public async Task GetAllAsync_ReportsTheProviderTypeFlagPerGateway()
    {
        _enabledProviderTypes = "API-KEY";
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>())
            .Returns(new List<GatewayConfiguration> { CreateEntity(providerType: "api-key"), CreateEntity(providerType: "anthropic-subscription") });

        var results = await CreateSut().GetAllAsync();

        Assert.True(results[0].ProviderTypeEnabled);
        Assert.False(results[1].ProviderTypeEnabled);
        Assert.All(results, result => Assert.True(result.Enabled));
    }

    [Fact]
    public async Task GetByIdAsync_ReportsADisabledProviderType()
    {
        _enabledProviderTypes = "api-key";
        var entity = StoreEntity("anthropic-subscription");

        var result = await CreateSut().GetByIdAsync(entity.Id);

        Assert.False(result.ProviderTypeEnabled);
    }

    [Fact]
    public async Task CreateClaudeCodeCopyAsync_CopyTypeDisabledOnServer_ReturnsASwitchedOffCopy()
    {
        AddProvider("anthropic-api-key");
        _enabledProviderTypes = "api-key";
        var source = StoreApiKeyGateway();
        StoreAllPriorities(1);
        CaptureAdds();

        var response = await CreateSut().CreateClaudeCodeCopyAsync(source.Id);

        Assert.False(response.Enabled);
        Assert.False(response.ProviderTypeEnabled);
    }

    [Fact]
    public async Task CreateClaudeCodeCopyAsync_CopyTypeEnabledOnServer_ReturnsAnEnabledCopy()
    {
        AddProvider("anthropic-api-key");
        var source = StoreApiKeyGateway();
        StoreAllPriorities(1);
        CaptureAdds();

        var response = await CreateSut().CreateClaudeCodeCopyAsync(source.Id);

        Assert.True(response.Enabled);
        Assert.True(response.ProviderTypeEnabled);
    }

    private void MarkDown(GatewayConfiguration entity) =>
        _health.Put(GatewayHealth.Rehydrate(entity.Id, 0, 2, _clock.GetUtcNow().AddMinutes(5), _clock.GetUtcNow(), _clock.GetUtcNow(), "HTTP 529", null, 0, 0));

    [Fact]
    public async Task GetByIdAsync_ReportsTheGatewayHealth_WithMaxTrips()
    {
        AddProvider("openai");
        var entity = StoreEntity();
        MarkDown(entity);

        var health = (await CreateSut().GetByIdAsync(entity.Id)).Health;

        Assert.Equal("down", health.State);
        Assert.Equal(_clock.GetUtcNow().AddMinutes(5), health.DownUntil);
        Assert.Equal((2, 3), (health.TripCount, health.MaxTrips));
        Assert.Equal("HTTP 529", health.LastFailureReason);
    }

    [Fact]
    public async Task GetAllAsync_GatewayWithoutHealthRow_IsUp()
    {
        AddProvider("openai");
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>()).Returns([CreateEntity()]);

        var health = Assert.Single(await CreateSut().GetAllAsync()).Health;

        Assert.Equal("up", health.State);
        Assert.Null(health.DownUntil);
        Assert.Equal((0, 0, 3), (health.ConsecutiveFailures, health.TripCount, health.MaxTrips));
    }

    [Fact]
    public async Task SetEnabledAsync_SwitchingAGatewayOn_ResetsItsHealth()
    {
        AddProvider("openai");
        var entity = StoreEntity();
        entity.Disable();
        MarkDown(entity);

        var response = await CreateSut().SetEnabledAsync(entity.Id, true);

        Assert.Empty(_health.Rows);
        Assert.Equal("up", response.Health.State);
    }

    [Fact]
    public async Task SetEnabledAsync_SwitchingAGatewayOff_KeepsItsHealth()
    {
        AddProvider("openai");
        var entity = StoreEntity();
        MarkDown(entity);

        await CreateSut().SetEnabledAsync(entity.Id, false);

        Assert.Single(_health.Rows);
    }

    [Fact]
    public async Task UpdateAsync_SwitchingAGatewayOn_ResetsItsHealth()
    {
        AddProvider("openai");
        var entity = StoreEntity();
        entity.Disable();
        MarkDown(entity);

        await CreateSut().UpdateAsync(entity.Id, new UpdateGatewayConfigurationRequest { Enabled = true });

        Assert.Empty(_health.Rows);
    }

    [Fact]
    public async Task ResetHealthAsync_ClearsTheHealthRow()
    {
        var entity = StoreEntity();
        MarkDown(entity);

        await CreateSut().ResetHealthAsync(entity.Id);

        Assert.Empty(_health.Rows);
    }

    [Fact]
    public async Task ResetHealthAsync_UnknownGateway_IsNotFound() =>
        await Assert.ThrowsAsync<GatewayNotFoundException>(() => CreateSut().ResetHealthAsync(Guid.NewGuid()));
}
