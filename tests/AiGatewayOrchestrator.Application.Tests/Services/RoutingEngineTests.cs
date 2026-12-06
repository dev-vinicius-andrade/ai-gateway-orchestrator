using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services;

public sealed class RoutingEngineTests
{
    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly IContextSummarizer _summarizer = Substitute.For<IContextSummarizer>();
    private readonly List<IGatewayProvider> _providers = [];

    private RoutingEngine CreateSut() => new(_repository, _providers, _summarizer);

    private static GatewayPrompt CreatePrompt(string content = "test prompt") =>
        new(content, [new ChatMessage("user", content)], "model-1", EffortLevel.Medium, false);

    private static GatewayConfiguration CreateConfig(
        string providerType = "openai",
        int priority = 1,
        string modelId = "gpt-4") =>
        GatewayConfiguration.Create(
            $"config-{providerType}",
            providerType,
            Priority.From(priority),
            modelId,
            EffortLevel.Medium,
            false,
            new Dictionary<string, string>());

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

        Assert.Equal(expectedResponse, result);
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

        Assert.Equal(expectedResponse, result);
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

        Assert.Equal(expectedResponse, result);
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