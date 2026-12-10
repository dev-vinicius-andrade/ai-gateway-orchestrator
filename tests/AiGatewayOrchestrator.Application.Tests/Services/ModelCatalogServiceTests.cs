using System.Net;
using AiGatewayOrchestrator.Application.Configuration;
using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services;

public sealed class ModelCatalogServiceTests
{
    private const string Subscription = "anthropic-subscription";
    private const string ApiKey = "api-key";
    private const string AnthropicApiKey = "anthropic-api-key";

    private static readonly ModelInfo[] BuiltInModels = [new("claude-fable-5-2", "Claude Fable 5.2", true)];

    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly List<IGatewayProvider> _providers = [];
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 10, 1, 0, 0, TimeSpan.Zero));
    private readonly ModelCatalogOptions _options = new();
    private readonly ModelCatalogCache _cache;
    private readonly IGatewayProvider _subscriptionProvider;
    private readonly IGatewayProvider _apiKeyProvider;

    public ModelCatalogServiceTests()
    {
        _cache = new ModelCatalogCache(_time, Options.Create(_options));
        _subscriptionProvider = AddProvider(Subscription);
        _apiKeyProvider = AddProvider(ApiKey);
        _subscriptionProvider.ListModelsAsync(null, Arg.Any<CancellationToken>()).Returns(BuiltInModels);
        UseConfigurations();
    }

    private ModelCatalogService CreateSut() =>
        new(_repository, _providers, _cache, _time, Options.Create(_options), NullLogger<ModelCatalogService>.Instance);

    private IGatewayProvider AddProvider(string providerType)
    {
        var provider = Substitute.For<IGatewayProvider>();
        provider.ProviderType.Returns(providerType);
        provider.CanHandle(providerType).Returns(true);
        _providers.Add(provider);
        return provider;
    }

    private void UseConfigurations(params GatewayConfiguration[] configurations) =>
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>()).Returns(configurations);

    private static GatewayConfiguration Gateway(string name, string providerType, int priority, bool enabled = true) =>
        GatewayConfiguration.Create(
            name,
            providerType,
            Priority.From(priority),
            "model",
            EffortLevel.Medium,
            ultraMode: false,
            new Dictionary<string, string> { ["apiKey"] = $"secret-of-{name}", ["baseUrl"] = "https://example.test" },
            enabled);

    private static ModelInfo Model(string id) => new(id, id, false);

    [Fact]
    public async Task GetCatalogAsync_GroupsGatewaysByPriorityIncludingDisabled_SkipsSubscription_BuiltInLast()
    {
        var first = Gateway("first", ApiKey, 1);
        var subscription = Gateway("sub", Subscription, 2);
        var disabled = Gateway("off", ApiKey, 3, enabled: false);
        UseConfigurations(first, subscription, disabled);
        _apiKeyProvider.ListModelsAsync(first.Credentials, Arg.Any<CancellationToken>()).Returns([Model("m-first")]);
        _apiKeyProvider.ListModelsAsync(disabled.Credentials, Arg.Any<CancellationToken>()).Returns([Model("m-off")]);

        var catalog = await CreateSut().GetCatalogAsync(refresh: false);

        Assert.Collection(
            catalog.Groups,
            group => AssertGatewayGroup(group, first, "m-first"),
            group => AssertGatewayGroup(group, disabled, "m-off"),
            group =>
            {
                Assert.Equal("built-in", group.Source);
                Assert.Null(group.GatewayId);
                Assert.Null(group.GatewayName);
                Assert.Equal(Subscription, group.ProviderType);
                Assert.Null(group.Error);
                var model = Assert.Single(group.Models);
                Assert.Equal("claude-fable-5-2", model.Id);
                Assert.Equal("Claude Fable 5.2", model.Name);
                Assert.True(model.SupportsUltraMode);
            });
        Assert.Equal(_time.GetUtcNow(), catalog.FetchedAt);
        await _subscriptionProvider.DidNotReceive().ListModelsAsync(subscription.Credentials, Arg.Any<CancellationToken>());
    }

    private static void AssertGatewayGroup(ModelCatalogGroupResponse group, GatewayConfiguration gateway, string modelId)
    {
        Assert.Equal("gateway", group.Source);
        Assert.Equal(gateway.Id, group.GatewayId);
        Assert.Equal(gateway.Name, group.GatewayName);
        Assert.Equal(gateway.ProviderType, group.ProviderType);
        Assert.Null(group.Error);
        Assert.Equal(modelId, Assert.Single(group.Models).Id);
    }

    [Fact]
    public async Task GetCatalogAsync_NoGateways_ReturnsOnlyBuiltInGroup()
    {
        var catalog = await CreateSut().GetCatalogAsync(refresh: false);

        Assert.Equal("built-in", Assert.Single(catalog.Groups).Source);
    }

    [Fact]
    public async Task GetCatalogAsync_ProviderFailure_FillsErrorWithProviderMessageAndKeepsOtherGroups()
    {
        var failing = Gateway("8token", ApiKey, 1);
        var working = Gateway("ghost", ApiKey, 2);
        UseConfigurations(failing, working);
        _apiKeyProvider.ListModelsAsync(failing.Credentials, Arg.Any<CancellationToken>())
            .ThrowsAsync(new TestProviderException("API key gateway returned 401 (Unauthorized)", HttpStatusCode.Unauthorized));
        _apiKeyProvider.ListModelsAsync(working.Credentials, Arg.Any<CancellationToken>()).Returns([Model("m")]);

        var catalog = await CreateSut().GetCatalogAsync(refresh: false);

        Assert.Equal(3, catalog.Groups.Count);
        Assert.Equal("API key gateway returned 401 (Unauthorized)", catalog.Groups[0].Error);
        Assert.Empty(catalog.Groups[0].Models);
        Assert.Null(catalog.Groups[1].Error);
        Assert.Single(catalog.Groups[1].Models);
    }

    [Fact]
    public async Task GetCatalogAsync_ProviderThrowsSynchronously_FillsError()
    {
        var gateway = Gateway("sync", ApiKey, 1);
        UseConfigurations(gateway);
        _apiKeyProvider.ListModelsAsync(gateway.Credentials, Arg.Any<CancellationToken>())
            .Throws(new TestProviderException("API key gateway could not be reached"));

        var catalog = await CreateSut().GetCatalogAsync(refresh: false);

        Assert.Equal("API key gateway could not be reached", catalog.Groups[0].Error);
    }

    [Fact]
    public async Task GetCatalogAsync_UnexpectedException_KeepsOnlyTheTypeName()
    {
        var gateway = Gateway("odd", ApiKey, 1);
        UseConfigurations(gateway);
        _apiKeyProvider.ListModelsAsync(gateway.Credentials, Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("secret-of-odd leaked"));

        var catalog = await CreateSut().GetCatalogAsync(refresh: false);

        Assert.Equal("unexpected error (InvalidOperationException)", catalog.Groups[0].Error);
    }

    [Fact]
    public async Task GetCatalogAsync_GatewayWithoutProvider_FillsErrorWithNoProviderMessage()
    {
        var gateway = Gateway("legacy", "retired-type", 1);
        UseConfigurations(gateway);

        var catalog = await CreateSut().GetCatalogAsync(refresh: false);

        Assert.Equal("No gateway provider registered for type 'retired-type'.", catalog.Groups[0].Error);
        Assert.Empty(catalog.Groups[0].Models);
    }

    [Fact]
    public async Task GetCatalogAsync_ProviderIgnoringItsToken_TimesOutWithoutFailingTheResponse()
    {
        _options.GatewayTimeout = TimeSpan.FromMilliseconds(50);
        var slow = Gateway("slow", ApiKey, 1);
        var fast = Gateway("fast", AnthropicApiKey, 2);
        UseConfigurations(slow, fast);
        var never = new TaskCompletionSource<IReadOnlyList<ModelInfo>>();
        _apiKeyProvider.ListModelsAsync(slow.Credentials, Arg.Any<CancellationToken>()).Returns(never.Task);
        AddProvider(AnthropicApiKey).ListModelsAsync(fast.Credentials, Arg.Any<CancellationToken>()).Returns([Model("m-fast")]);

        var catalog = await CreateSut().GetCatalogAsync(refresh: false);

        Assert.Equal("timed out after 0.05 s", catalog.Groups[0].Error);
        Assert.Empty(catalog.Groups[0].Models);
        Assert.Equal("m-fast", Assert.Single(catalog.Groups[1].Models).Id);
        Assert.Single(catalog.Groups[2].Models);
    }

    [Fact]
    public async Task GetCatalogAsync_ProviderHonouringItsToken_IsCancelledAtTheDeadline()
    {
        _options.GatewayTimeout = TimeSpan.FromMilliseconds(50);
        var slow = Gateway("slow", ApiKey, 1);
        UseConfigurations(slow);
        _apiKeyProvider.ListModelsAsync(slow.Credentials, Arg.Any<CancellationToken>())
            .Returns(async callInfo =>
            {
                await Task.Delay(Timeout.Infinite, callInfo.ArgAt<CancellationToken>(1));
                return (IReadOnlyList<ModelInfo>)[];
            });

        var catalog = await CreateSut().GetCatalogAsync(refresh: false);

        Assert.Equal("timed out after 0.05 s", catalog.Groups[0].Error);
    }

    [Fact]
    public void DefaultGatewayTimeout_IsTenSeconds() =>
        Assert.Equal(TimeSpan.FromSeconds(10), new ModelCatalogOptions().GatewayTimeout);

    [Fact]
    public async Task GetCatalogAsync_CallerCancels_Throws()
    {
        var gateway = Gateway("slow", ApiKey, 1);
        UseConfigurations(gateway);
        _apiKeyProvider.ListModelsAsync(gateway.Credentials, Arg.Any<CancellationToken>())
            .Returns(new TaskCompletionSource<IReadOnlyList<ModelInfo>>().Task);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateSut().GetCatalogAsync(refresh: false, cancellation.Token));
        Assert.Null(_cache.TryGet());
    }

    [Fact]
    public async Task GetCatalogAsync_DuplicateIdsInsideOneGroup_KeepFirstInProviderOrder()
    {
        var gateway = Gateway("dupes", ApiKey, 1);
        UseConfigurations(gateway);
        _apiKeyProvider.ListModelsAsync(gateway.Credentials, Arg.Any<CancellationToken>())
            .Returns([new ModelInfo("b", "B first", true), Model("a"), new ModelInfo("b", "B again", false), Model("c")]);

        var catalog = await CreateSut().GetCatalogAsync(refresh: false);

        var models = catalog.Groups[0].Models;
        Assert.Equal(["b", "a", "c"], models.Select(model => model.Id));
        Assert.Equal("B first", models[0].Name);
    }

    [Fact]
    public async Task GetCatalogAsync_SameIdInDifferentGroups_IsKeptInEach()
    {
        var first = Gateway("one", ApiKey, 1);
        var second = Gateway("two", ApiKey, 2);
        UseConfigurations(first, second);
        _apiKeyProvider.ListModelsAsync(Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<CancellationToken>())
            .Returns([Model("shared")]);

        var catalog = await CreateSut().GetCatalogAsync(refresh: false);

        Assert.Equal("shared", Assert.Single(catalog.Groups[0].Models).Id);
        Assert.Equal("shared", Assert.Single(catalog.Groups[1].Models).Id);
    }

    [Fact]
    public async Task GetCatalogAsync_WithinCacheDuration_ServesCachedCatalog()
    {
        var sut = CreateSut();
        var first = await sut.GetCatalogAsync(refresh: false);
        _time.Advance(TimeSpan.FromMinutes(9));

        var second = await sut.GetCatalogAsync(refresh: false);

        Assert.Same(first, second);
        await _repository.Received(1).GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>());
        await _subscriptionProvider.Received(1).ListModelsAsync(null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetCatalogAsync_AfterTenMinutes_RebuildsCatalog()
    {
        var sut = CreateSut();
        var first = await sut.GetCatalogAsync(refresh: false);
        _time.Advance(TimeSpan.FromMinutes(10));

        var second = await sut.GetCatalogAsync(refresh: false);

        Assert.NotSame(first, second);
        Assert.Equal(_time.GetUtcNow(), second.FetchedAt);
        await _repository.Received(2).GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetCatalogAsync_Refresh_BypassesAndRefreshesCache()
    {
        var sut = CreateSut();
        var first = await sut.GetCatalogAsync(refresh: false);

        var refreshed = await sut.GetCatalogAsync(refresh: true);
        var afterRefresh = await sut.GetCatalogAsync(refresh: false);

        Assert.NotSame(first, refreshed);
        Assert.Same(refreshed, afterRefresh);
        await _repository.Received(2).GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetCatalogAsync_AfterInvalidate_RebuildsCatalog()
    {
        var sut = CreateSut();
        var first = await sut.GetCatalogAsync(refresh: false);
        _cache.Invalidate();

        var second = await sut.GetCatalogAsync(refresh: false);

        Assert.NotSame(first, second);
    }

    [Fact]
    public async Task GetCatalogAsync_FailedGroups_AreCachedToo()
    {
        var gateway = Gateway("down", ApiKey, 1);
        UseConfigurations(gateway);
        _apiKeyProvider.ListModelsAsync(gateway.Credentials, Arg.Any<CancellationToken>())
            .ThrowsAsync(new TestProviderException("API key gateway returned 503 (ServiceUnavailable)"));
        var sut = CreateSut();
        await sut.GetCatalogAsync(refresh: false);

        var second = await sut.GetCatalogAsync(refresh: false);

        Assert.Equal("API key gateway returned 503 (ServiceUnavailable)", second.Groups[0].Error);
        await _apiKeyProvider.Received(1).ListModelsAsync(gateway.Credentials, Arg.Any<CancellationToken>());
    }

    private sealed class TestProviderException(string message, HttpStatusCode? statusCode = null)
        : GatewayProviderException(message, statusCode);
}
