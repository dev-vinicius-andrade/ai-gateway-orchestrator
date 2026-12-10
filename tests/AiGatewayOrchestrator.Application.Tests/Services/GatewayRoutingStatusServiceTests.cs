using System.Net;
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

public sealed class GatewayRoutingStatusServiceTests
{
    private const string Secret = "stored-secret-key";

    private static readonly IReadOnlyDictionary<string, string> StoredCredentials =
        new Dictionary<string, string> { ["apiKey"] = Secret, ["baseUrl"] = "https://own.example.com" };

    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly List<IGatewayProvider> _providers = [];
    private readonly InMemoryGatewayHealthRepository _health = new();
    private readonly RecordingEventRecorder _events = new();
    private readonly ManualTimeProvider _clock = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));

    private GatewayHealthTracker HealthTracker() => TestHealthTrackers.Create(_health, _repository, _events, _clock);

    private string? _enabledProviderTypes;

    private GatewayRoutingStatusService CreateSut() => new(_repository, _providers, TestProviderTypePolicies.Create(_enabledProviderTypes), HealthTracker());

    private GatewayConfiguration StoreEntity(string providerType = "openai")
    {
        var entity = GatewayConfiguration.Rehydrate(
            Guid.CreateVersion7(),
            "test-config",
            providerType,
            Priority.From(1),
            "gpt-4",
            EffortLevel.Medium,
            false,
            StoredCredentials,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);
        _repository.GetByIdAsync(entity.Id, Arg.Any<CancellationToken>()).Returns(entity);
        return entity;
    }

    private IGatewayProvider AddProvider(string providerType, Task<IReadOnlyList<ModelInfo>> listModelsResult)
    {
        var provider = Substitute.For<IGatewayProvider>();
        provider.CanHandle(providerType).Returns(true);
        provider.ListModelsAsync(Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<CancellationToken>())
            .Returns(listModelsResult);
        _providers.Add(provider);
        return provider;
    }

    private static Task<IReadOnlyList<ModelInfo>> Fails(Exception exception) =>
        Task.FromException<IReadOnlyList<ModelInfo>>(exception);

    [Fact]
    public async Task GetStatusAsync_ReturnsReachableWithoutDetailWhenProbeSucceeds()
    {
        var entity = StoreEntity();
        AddProvider(entity.ProviderType, Task.FromResult<IReadOnlyList<ModelInfo>>([new ModelInfo("gpt-4", "GPT-4", false)]));

        var result = await CreateSut().GetStatusAsync(entity.Id);

        Assert.Equal(entity.Id, result.GatewayId);
        Assert.Equal(entity.ProviderType, result.ProviderType);
        Assert.Equal("reachable", result.Status);
        Assert.NotNull(result.CheckedAt);
        Assert.Null(result.Detail);
    }

    [Fact]
    public async Task GetStatusAsync_TurnedOffGateway_ReturnsDisabledWithoutProbing()
    {
        var entity = StoreEntity();
        entity.Disable();
        var provider = AddProvider(entity.ProviderType, Task.FromResult<IReadOnlyList<ModelInfo>>([]));

        var result = await CreateSut().GetStatusAsync(entity.Id);

        Assert.Equal("disabled", result.Status);
        Assert.Equal("turned off for this gateway", result.Detail);
        Assert.Null(result.CheckedAt);
        Assert.Equal(entity.Id, result.GatewayId);
        await provider.DidNotReceiveWithAnyArgs().ListModelsAsync(default, default);
    }

    [Fact]
    public async Task GetStatusAsync_DisabledProviderType_ReturnsDisabledWithoutProbing()
    {
        _enabledProviderTypes = "api-key";
        var entity = StoreEntity("anthropic-subscription");
        var provider = AddProvider(entity.ProviderType, Task.FromResult<IReadOnlyList<ModelInfo>>([]));

        var result = await CreateSut().GetStatusAsync(entity.Id);

        Assert.Equal("disabled", result.Status);
        Assert.Equal("provider type anthropic-subscription is disabled in the server configuration", result.Detail);
        Assert.Null(result.CheckedAt);
        await provider.DidNotReceiveWithAnyArgs().ListModelsAsync(default, default);
    }

    [Fact]
    public async Task GetStatusAsync_TurnedOffGatewayOfDisabledType_ReportsTheTypeReason()
    {
        _enabledProviderTypes = "api-key";
        var entity = StoreEntity("anthropic-subscription");
        entity.Disable();

        var result = await CreateSut().GetStatusAsync(entity.Id);

        Assert.Equal("disabled", result.Status);
        Assert.Equal("provider type anthropic-subscription is disabled in the server configuration", result.Detail);
    }

    [Fact]
    public async Task GetStatusAsync_ProbesWithTheConfigurationsOwnCredentials()
    {
        var entity = StoreEntity();
        var provider = AddProvider(entity.ProviderType, Task.FromResult<IReadOnlyList<ModelInfo>>([]));

        await CreateSut().GetStatusAsync(entity.Id);

        await provider.Received(1).ListModelsAsync(StoredCredentials, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "HTTP 401: credentials rejected")]
    [InlineData(HttpStatusCode.Forbidden, "HTTP 403: credentials rejected")]
    [InlineData(HttpStatusCode.TooManyRequests, "HTTP 429: rate limited")]
    [InlineData(HttpStatusCode.InternalServerError, "HTTP 500: gateway error")]
    public async Task GetStatusAsync_HttpFailure_ReturnsUnreachableWithStatusDetail(HttpStatusCode status, string expectedDetail)
    {
        var entity = StoreEntity();
        AddProvider(entity.ProviderType, Fails(new TestProviderException($"rejected {Secret}", status)));

        var result = await CreateSut().GetStatusAsync(entity.Id);

        Assert.Equal("unreachable", result.Status);
        Assert.NotNull(result.CheckedAt);
        Assert.Equal(expectedDetail, result.Detail);
    }

    [Fact]
    public async Task GetStatusAsync_ProviderTimeout_ReturnsUnreachableTimedOut()
    {
        var entity = StoreEntity();
        AddProvider(entity.ProviderType, Fails(new TestProviderException("gateway request timed out", isTimeout: true)));

        var result = await CreateSut().GetStatusAsync(entity.Id);

        Assert.Equal("unreachable", result.Status);
        Assert.Equal("timed out", result.Detail);
    }

    [Fact]
    public async Task GetStatusAsync_CancellationNotRequestedByCaller_ReturnsUnreachableTimedOut()
    {
        var entity = StoreEntity();
        AddProvider(entity.ProviderType, Fails(new OperationCanceledException("timed out")));

        var result = await CreateSut().GetStatusAsync(entity.Id);

        Assert.Equal("unreachable", result.Status);
        Assert.NotNull(result.CheckedAt);
        Assert.Equal("timed out", result.Detail);
    }

    [Fact]
    public async Task GetStatusAsync_ProviderFailureWithoutStatus_UsesItsSafeMessage()
    {
        var entity = StoreEntity();
        AddProvider(entity.ProviderType, Fails(new TestProviderException("Missing 'apiKey' credential for the API key gateway")));

        var result = await CreateSut().GetStatusAsync(entity.Id);

        Assert.Equal("unreachable", result.Status);
        Assert.Equal("Missing 'apiKey' credential for the API key gateway", result.Detail);
    }

    [Fact]
    public async Task GetStatusAsync_UnexpectedFailure_ReturnsGenericDetailWithoutItsMessage()
    {
        var entity = StoreEntity();
        var provider = AddProvider(entity.ProviderType, Fails(new HttpRequestException($"boom https://own.example.com?key={Secret}")));

        var result = await CreateSut().GetStatusAsync(entity.Id);

        Assert.Equal("unreachable", result.Status);
        Assert.Equal("probe failed", result.Detail);
        await provider.Received(1).ListModelsAsync(Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetStatusAsync_ReturnsUnknownWhenNoProviderMatches()
    {
        var entity = StoreEntity(providerType: "nonexistent");

        var result = await CreateSut().GetStatusAsync(entity.Id);

        Assert.Equal("unknown", result.Status);
        Assert.Null(result.CheckedAt);
        Assert.Equal(entity.Id, result.GatewayId);
        Assert.Equal("nonexistent", result.ProviderType);
        Assert.Equal("no provider for type 'nonexistent'", result.Detail);
    }

    [Fact]
    public async Task GetStatusAsync_ThrowsGatewayNotFoundForUnknownId()
    {
        var id = Guid.NewGuid();
        _repository.GetByIdAsync(id, Arg.Any<CancellationToken>()).Returns((GatewayConfiguration?)null);

        await Assert.ThrowsAsync<GatewayNotFoundException>(() => CreateSut().GetStatusAsync(id));
    }

    [Fact]
    public async Task GetStatusAsync_CallerCancellation_Propagates()
    {
        using var cts = new CancellationTokenSource();
        var entity = StoreEntity();
        var provider = Substitute.For<IGatewayProvider>();
        provider.CanHandle(entity.ProviderType).Returns(true);
        provider.ListModelsAsync(Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                cts.Cancel();
                return Fails(new OperationCanceledException(cts.Token));
            });
        _providers.Add(provider);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateSut().GetStatusAsync(entity.Id, cts.Token));
    }

    [Fact]
    public async Task GetStatusAsync_ForwardsCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        var entity = StoreEntity();
        var provider = AddProvider(entity.ProviderType, Task.FromResult<IReadOnlyList<ModelInfo>>([]));

        await CreateSut().GetStatusAsync(entity.Id, cts.Token);

        await _repository.Received(1).GetByIdAsync(entity.Id, cts.Token);
        await provider.Received(1).ListModelsAsync(StoredCredentials, cts.Token);
    }

    private sealed class TestProviderException(string message, HttpStatusCode? statusCode = null, bool isTimeout = false)
        : GatewayProviderException(message, statusCode, isTimeout);

    [Fact]
    public async Task GetStatusAsync_GatewayMarkedDown_ReportsDownWithoutProbing()
    {
        var entity = StoreEntity();
        var provider = AddProvider(entity.ProviderType, Task.FromResult<IReadOnlyList<ModelInfo>>([]));
        _health.Put(GatewayHealth.Rehydrate(entity.Id, 0, 1, _clock.GetUtcNow().AddMinutes(1), _clock.GetUtcNow(), _clock.GetUtcNow(), "HTTP 529", null, 0, 0));

        var result = await CreateSut().GetStatusAsync(entity.Id);

        Assert.Equal("down", result.Status);
        Assert.Null(result.CheckedAt);
        Assert.Equal("marked down until 12:01:00 UTC (trip 1 of 3): HTTP 529", result.Detail);
        await provider.DidNotReceiveWithAnyArgs().ListModelsAsync(default, default);
    }

    [Fact]
    public async Task GetStatusAsync_DownPeriodOver_ProbesAgain()
    {
        var entity = StoreEntity();
        AddProvider(entity.ProviderType, Task.FromResult<IReadOnlyList<ModelInfo>>([new ModelInfo("gpt-4", "GPT-4", false)]));
        _health.Put(GatewayHealth.Rehydrate(entity.Id, 0, 1, _clock.GetUtcNow().AddSeconds(-1), _clock.GetUtcNow().AddMinutes(-1), null, "HTTP 529", null, 0, 0));

        var result = await CreateSut().GetStatusAsync(entity.Id);

        Assert.Equal("reachable", result.Status);
    }
}
