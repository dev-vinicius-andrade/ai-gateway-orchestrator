using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Application.Services.Health;
using AiGatewayOrchestrator.Application.Tests.Services.Health;
using AiGatewayOrchestrator.Application.Tests.Services.Usage;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services;

public sealed class RoutingEngineTests
{
    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly IContextSummarizer _summarizer = Substitute.For<IContextSummarizer>();
    private readonly IRoutingHistoryStore _historyStore = Substitute.For<IRoutingHistoryStore>();
    private readonly List<IGatewayProvider> _providers = [];
    private readonly InMemoryGatewayHealthRepository _health = new();
    private readonly RecordingEventRecorder _events = new();
    private readonly ManualTimeProvider _clock = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));

    private GatewayHealthTracker HealthTracker() => TestHealthTrackers.Create(_health, _repository, _events, _clock);

    private string? _enabledProviderTypes;

    private RoutingEngine CreateSut() =>
        new(_repository, _providers, TestProviderTypePolicies.Create(_enabledProviderTypes), _summarizer, _historyStore, new RecordingUsageRecorder(), HealthTracker(), TimeProvider.System, NullLogger<RoutingEngine>.Instance);

    private static GatewayPrompt CreatePrompt(string content = "test prompt") =>
        new(content, [new ChatMessage("user", content)], "model-1", EffortLevel.Medium, false);

    private static GatewayConfiguration CreateConfig(
        string providerType = "openai",
        int priority = 1,
        string modelId = "gpt-4",
        IReadOnlyDictionary<string, string>? credentials = null) =>
        GatewayConfiguration.Create(
            $"config-{providerType}",
            providerType,
            Priority.From(priority),
            modelId,
            EffortLevel.Medium,
            false,
            credentials ?? new Dictionary<string, string>());

    private static IGatewayProvider CreateProvider(string providerType, Func<GatewayPrompt, GatewayResponse> respond)
    {
        var provider = Substitute.For<IGatewayProvider>();
        provider.CanHandle(providerType).Returns(true);
        provider.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => respond(callInfo.ArgAt<GatewayPrompt>(0)));
        return provider;
    }

    [Fact]
    public async Task RouteAsync_PassesConfigurationCredentialsToProvider()
    {
        var credentials = new Dictionary<string, string> { ["apiKey"] = "key-1", ["baseUrl"] = "https://one.test" };
        var config = CreateConfig("openai", credentials: credentials);
        GatewayPrompt? received = null;
        _providers.Add(CreateProvider("openai", prompt =>
        {
            received = prompt;
            return new GatewayResponse("ok", "gpt-4", 1);
        }));
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>())
            .Returns(new List<GatewayConfiguration> { config });

        await CreateSut().RouteAsync(CreatePrompt());

        Assert.NotNull(received);
        Assert.Same(config.Credentials, received.Credentials);
        Assert.Equal(config.ModelId, received.ModelId);
    }

    [Fact]
    public async Task RouteAsync_AfterFailover_EachProviderReceivesItsOwnConfigurationCredentials()
    {
        var firstCredentials = new Dictionary<string, string> { ["oauthAccessToken"] = "token-first" };
        var secondCredentials = new Dictionary<string, string> { ["apiKey"] = "key-second", ["baseUrl"] = "https://two.test" };
        var config1 = CreateConfig("anthropic", 1, "claude-3", firstCredentials);
        var config2 = CreateConfig("openai", 2, "gpt-4", secondCredentials);
        GatewayPrompt? firstReceived = null;
        GatewayPrompt? secondReceived = null;
        _providers.Add(CreateProvider("anthropic", prompt =>
        {
            firstReceived = prompt;
            throw new InvalidOperationException("down");
        }));
        _providers.Add(CreateProvider("openai", prompt =>
        {
            secondReceived = prompt;
            return new GatewayResponse("ok", "gpt-4", 1);
        }));
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>())
            .Returns(new List<GatewayConfiguration> { config1, config2 });
        _summarizer.SummarizeAsync(Arg.Any<IReadOnlyList<ChatMessage>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.ArgAt<IReadOnlyList<ChatMessage>>(0));

        await CreateSut().RouteAsync(CreatePrompt());

        Assert.NotNull(firstReceived);
        Assert.NotNull(secondReceived);
        Assert.Same(config1.Credentials, firstReceived.Credentials);
        Assert.Same(config2.Credentials, secondReceived.Credentials);
        Assert.Equal("gpt-4", secondReceived.ModelId);
    }

    [Fact]
    public async Task RouteAsync_ThrowsNoGatewaysConfiguredWhenNoConfigurationsExist()
    {
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>())
            .Returns(new List<GatewayConfiguration>());

        await Assert.ThrowsAsync<NoGatewaysConfiguredException>(() => CreateSut().RouteAsync(CreatePrompt()));
    }

    [Fact]
    public async Task RouteAsync_SkipsTurnedOffGateway_WithoutCallingItsProvider()
    {
        var disabled = CreateConfig("anthropic", 1, "claude-3");
        disabled.Disable();
        var active = CreateConfig("openai", 2);
        var disabledProvider = CreateProvider("anthropic", _ => new GatewayResponse("wrong", "claude-3", 1));
        _providers.Add(disabledProvider);
        _providers.Add(CreateProvider("openai", _ => new GatewayResponse("ok", "gpt-4", 1)));
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>())
            .Returns(new List<GatewayConfiguration> { disabled, active });

        var result = await CreateSut().RouteAsync(CreatePrompt());

        Assert.Equal("config-openai", result.ServedByGatewayName);
        Assert.Equal(1, result.Attempts);
        await disabledProvider.DidNotReceiveWithAnyArgs().SendPromptAsync(default!, default);
    }

    [Fact]
    public async Task RouteAsync_SkipsGatewayWhoseProviderTypeIsDisabled()
    {
        _enabledProviderTypes = "openai";
        var typeDisabled = CreateConfig("anthropic", 1, "claude-3");
        var active = CreateConfig("openai", 2);
        var typeDisabledProvider = CreateProvider("anthropic", _ => new GatewayResponse("wrong", "claude-3", 1));
        _providers.Add(typeDisabledProvider);
        _providers.Add(CreateProvider("openai", _ => new GatewayResponse("ok", "gpt-4", 1)));
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>())
            .Returns(new List<GatewayConfiguration> { typeDisabled, active });

        var result = await CreateSut().RouteAsync(CreatePrompt());

        Assert.Equal("config-openai", result.ServedByGatewayName);
        await typeDisabledProvider.DidNotReceiveWithAnyArgs().SendPromptAsync(default!, default);
    }

    [Fact]
    public async Task RouteAsync_NoActiveGateway_ThrowsNoGatewaysConfiguredNamingTheDisabledCount()
    {
        _enabledProviderTypes = "openai";
        var turnedOff = CreateConfig("openai", 1);
        turnedOff.Disable();
        var typeDisabled = CreateConfig("anthropic", 2, "claude-3");
        var provider = CreateProvider("openai", _ => new GatewayResponse("wrong", "gpt-4", 1));
        _providers.Add(provider);
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>())
            .Returns(new List<GatewayConfiguration> { turnedOff, typeDisabled });

        var ex = await Assert.ThrowsAsync<NoGatewaysConfiguredException>(() => CreateSut().RouteAsync(CreatePrompt()));

        Assert.Equal("No active gateway: 2 gateways are disabled.", ex.Message);
        await provider.DidNotReceiveWithAnyArgs().SendPromptAsync(default!, default);
        await _historyStore.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task RouteAsync_ReturnsResponseOnFirstSuccess()
    {
        var config = CreateConfig();
        var expectedResponse = new GatewayResponse("response", "gpt-4", 10);
        var provider = Substitute.For<IGatewayProvider>();
        provider.CanHandle("openai").Returns(true);
        provider.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>())
            .Returns(expectedResponse);
        _providers.Add(provider);
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>())
            .Returns(new List<GatewayConfiguration> { config });

        var result = await CreateSut().RouteAsync(CreatePrompt());

        Assert.Equal(expectedResponse, result.Response);
        Assert.Equal("config-openai", result.ServedByGatewayName);
        Assert.Equal(1, result.Attempts);
    }

    [Fact]
    public async Task RouteAsync_FailsOverToNextProviderOnException()
    {
        var config1 = CreateConfig("openai", 1);
        var config2 = CreateConfig("anthropic", 2, "claude-3");
        var failingProvider = Substitute.For<IGatewayProvider>();
        failingProvider.CanHandle("openai").Returns(true);
        failingProvider.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("API error"));
        var successProvider = Substitute.For<IGatewayProvider>();
        successProvider.CanHandle("anthropic").Returns(true);
        var expectedResponse = new GatewayResponse("fallback response", "claude-3", 20);
        successProvider.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>())
            .Returns(expectedResponse);
        _providers.AddRange([failingProvider, successProvider]);
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>())
            .Returns(new List<GatewayConfiguration> { config1, config2 });
        _summarizer.SummarizeAsync(Arg.Any<IReadOnlyList<ChatMessage>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.ArgAt<IReadOnlyList<ChatMessage>>(0));

        var result = await CreateSut().RouteAsync(CreatePrompt());

        Assert.Equal(expectedResponse, result.Response);
        Assert.Equal("config-anthropic", result.ServedByGatewayName);
        Assert.Equal(2, result.Attempts);
        await _summarizer.Received(1).SummarizeAsync(
            Arg.Any<IReadOnlyList<ChatMessage>>(),
            "openai",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RouteAsync_ThrowsAllGatewaysFailedWhenAllFail()
    {
        var config1 = CreateConfig("openai", 1);
        var config2 = CreateConfig("anthropic", 2);
        var provider1 = Substitute.For<IGatewayProvider>();
        provider1.CanHandle("openai").Returns(true);
        provider1.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("error1"));
        var provider2 = Substitute.For<IGatewayProvider>();
        provider2.CanHandle("anthropic").Returns(true);
        provider2.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("error2"));
        _providers.AddRange([provider1, provider2]);
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>())
            .Returns(new List<GatewayConfiguration> { config1, config2 });
        _summarizer.SummarizeAsync(Arg.Any<IReadOnlyList<ChatMessage>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.ArgAt<IReadOnlyList<ChatMessage>>(0));

        var ex = await Assert.ThrowsAsync<AllGatewaysFailedException>(
            () => CreateSut().RouteAsync(CreatePrompt()));

        Assert.Equal(2, ex.Failures.Count);
        Assert.Contains("openai", ex.Failures[0]);
        Assert.Contains("anthropic", ex.Failures[1]);
    }

    [Fact]
    public async Task RouteAsync_SkipsConfigWithNoMatchingProvider()
    {
        var config1 = CreateConfig("unknown-provider", 1);
        var config2 = CreateConfig("openai", 2);
        var provider = Substitute.For<IGatewayProvider>();
        provider.CanHandle("openai").Returns(true);
        var expectedResponse = new GatewayResponse("ok", "gpt-4", 5);
        provider.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>())
            .Returns(expectedResponse);
        _providers.Add(provider);
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>())
            .Returns(new List<GatewayConfiguration> { config1, config2 });

        var result = await CreateSut().RouteAsync(CreatePrompt());

        Assert.Equal(expectedResponse, result.Response);
        Assert.Equal(2, result.Attempts);
        await _summarizer.DidNotReceive().SummarizeAsync(
            Arg.Any<IReadOnlyList<ChatMessage>>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RouteAsync_ForwardsCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        var token = cts.Token;
        var config = CreateConfig();
        var provider = Substitute.For<IGatewayProvider>();
        provider.CanHandle("openai").Returns(true);
        provider.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>())
            .Returns(new GatewayResponse("ok", "gpt-4", 1));
        _providers.Add(provider);
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>())
            .Returns(new List<GatewayConfiguration> { config });

        await CreateSut().RouteAsync(CreatePrompt(), token);

        await _repository.Received(1).GetAllOrderedByPriorityAsync(token);
        await provider.Received(1).SendPromptAsync(Arg.Any<GatewayPrompt>(), token);
    }

    [Fact]
    public async Task RouteAsync_CallsSummarizerBetweenFailures()
    {
        var config1 = CreateConfig("openai", 1);
        var config2 = CreateConfig("anthropic", 2);
        var summarizedMessages = new List<ChatMessage> { new("system", "summarized") };
        var provider1 = Substitute.For<IGatewayProvider>();
        provider1.CanHandle("openai").Returns(true);
        provider1.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("fail"));
        var provider2 = Substitute.For<IGatewayProvider>();
        provider2.CanHandle("anthropic").Returns(true);
        provider2.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>())
            .Returns(new GatewayResponse("ok", "claude-3", 10));
        _providers.AddRange([provider1, provider2]);
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>())
            .Returns(new List<GatewayConfiguration> { config1, config2 });
        _summarizer.SummarizeAsync(Arg.Any<IReadOnlyList<ChatMessage>>(), "openai", Arg.Any<CancellationToken>())
            .Returns(summarizedMessages);

        await CreateSut().RouteAsync(CreatePrompt());

        await _summarizer.Received(1).SummarizeAsync(
            Arg.Any<IReadOnlyList<ChatMessage>>(),
            "openai",
            Arg.Any<CancellationToken>());
    }
}