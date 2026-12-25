using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Services;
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

public sealed class RoutingEngineUsageTests
{
    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly IContextSummarizer _summarizer = Substitute.For<IContextSummarizer>();
    private readonly IRoutingHistoryStore _historyStore = Substitute.For<IRoutingHistoryStore>();
    private readonly IGatewayProvider _first = Substitute.For<IGatewayProvider>();
    private readonly IGatewayProvider _second = Substitute.For<IGatewayProvider>();
    private readonly RecordingUsageRecorder _usage = new();
    private readonly List<RoutingHistoryEntry> _recorded = [];

    public RoutingEngineUsageTests()
    {
        _historyStore
            .When(store => store.AddAsync(Arg.Any<RoutingHistoryEntry>(), Arg.Any<CancellationToken>()))
            .Do(callInfo => _recorded.Add(callInfo.ArgAt<RoutingHistoryEntry>(0)));
        _summarizer.SummarizeAsync(Arg.Any<IReadOnlyList<ChatMessage>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.ArgAt<IReadOnlyList<ChatMessage>>(0));
        _first.CanHandle("first").Returns(true);
        _second.CanHandle("second").Returns(true);
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>())
            .Returns([Config("first", 1), Config("second", 2)]);
    }

    private static GatewayConfiguration Config(string providerType, int priority) =>
        GatewayConfiguration.Create(providerType, providerType, Priority.From(priority), $"model-{providerType}", EffortLevel.Medium, false, new Dictionary<string, string>());

    private Task<Application.Models.RoutingResult> RouteAsync() =>
        new RoutingEngine(_repository, [_first, _second], TestProviderTypePolicies.Create(), _summarizer, _historyStore, _usage, TestHealthTrackers.AllUp(), TimeProvider.System, NullLogger<RoutingEngine>.Instance)
            .RouteAsync(new GatewayPrompt("hi", [new ChatMessage("user", "hi")], "", EffortLevel.Medium, false));

    private static void Answers(IGatewayProvider provider, GatewayResponse response) =>
        provider.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>()).Returns(response);

    private static void Fails(IGatewayProvider provider, Exception exception) =>
        provider.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>()).ThrowsAsync(exception);

    [Fact]
    public async Task ServedPrompt_IsCountedForTheConfiguredModel()
    {
        Answers(_first, new GatewayResponse("ok", "model-first-20261201", 9) { Usage = new TokenUsage(4, 100, 20, 9) });

        await RouteAsync();

        Assert.Equal(["first/model-first x1 4/100/20/9"], _usage.Lines);
        var entry = Assert.Single(_recorded);
        Assert.Equal((4, 100, 20, 9), (entry.InputTokens, entry.CacheReadTokens, entry.CacheWriteTokens, entry.TokensUsed));
    }

    [Fact]
    public async Task ProviderReportingOutputOnly_LeavesInputAndCacheUnknownInHistory()
    {
        Answers(_first, new GatewayResponse("ok", "m", 9));

        await RouteAsync();

        Assert.Equal(["first/model-first x1 0/0/0/9"], _usage.Lines);
        var entry = Assert.Single(_recorded);
        Assert.Equal(((int?)null, (int?)null, (int?)null), (entry.InputTokens, entry.CacheReadTokens, entry.CacheWriteTokens));
        Assert.Equal(9, entry.TokensUsed);
    }

    [Fact]
    public async Task FailedAttempt_CountsOnlyWhatItReported()
    {
        Fails(_first, new TestProviderException("empty content") { Usage = new TokenUsage(30, null, null, 8) });
        Answers(_second, new GatewayResponse("ok", "m", 5) { Usage = new TokenUsage(40, 2, null, 5) });

        await RouteAsync();

        Assert.Equal(["first/model-first x0 30/0/0/8", "second/model-second x1 40/2/0/5"], _usage.Lines);
        var entry = Assert.Single(_recorded);
        Assert.Equal((70, 2, null, 5), (entry.InputTokens, entry.CacheReadTokens, entry.CacheWriteTokens, entry.TokensUsed));
    }

    [Fact]
    public async Task EveryGatewayFailedWithoutUsage_RecordsNothing()
    {
        Fails(_first, new TestProviderException("down"));
        Fails(_second, new InvalidOperationException("boom"));

        await Assert.ThrowsAsync<AllGatewaysFailedException>(RouteAsync);

        Assert.Empty(_usage.Lines);
        Assert.Null(Assert.Single(_recorded).InputTokens);
    }

    private sealed class TestProviderException(string message) : GatewayProviderException(message);
}
