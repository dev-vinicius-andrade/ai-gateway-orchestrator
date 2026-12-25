using System.Net;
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
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services;

/// <summary>Playground routing with per-gateway fallback models: a gateway's models are tried in order before the next gateway.</summary>
public sealed class RoutingEngineFallbackModelsTests
{
    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly IContextSummarizer _summarizer = Substitute.For<IContextSummarizer>();
    private readonly IRoutingHistoryStore _historyStore = Substitute.For<IRoutingHistoryStore>();
    private readonly InMemoryGatewayHealthRepository _health = new();
    private readonly ManualTimeProvider _clock = new(new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero));
    private readonly ScriptedProvider _first = new("first-type");
    private readonly ScriptedProvider _second = new("second-type");
    private readonly List<RoutingHistoryEntry> _recorded = [];
    private readonly GatewayConfiguration _primary = Config("first-type", 1, "model-a", "model-b", "model-c");
    private readonly GatewayConfiguration _backup = Config("second-type", 2, "model-z");

    public RoutingEngineFallbackModelsTests()
    {
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>()).Returns(new List<GatewayConfiguration> { _primary, _backup });
        _summarizer.SummarizeAsync(Arg.Any<IReadOnlyList<ChatMessage>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => (IReadOnlyList<ChatMessage>)[.. callInfo.ArgAt<IReadOnlyList<ChatMessage>>(0), new ChatMessage("system", "summary")]);
        _historyStore
            .When(store => store.AddAsync(Arg.Any<RoutingHistoryEntry>(), Arg.Any<CancellationToken>()))
            .Do(callInfo => _recorded.Add(callInfo.ArgAt<RoutingHistoryEntry>(0)));
        _second.Serves("model-z");
    }

    private static GatewayConfiguration Config(string providerType, int priority, string modelId, params string[] fallbackModelIds) =>
        GatewayConfiguration.Create(
            $"config-{providerType}", providerType, Priority.From(priority), modelId, EffortLevel.Medium, false, new Dictionary<string, string>(),
            fallbackModelIds: fallbackModelIds);

    private RoutingEngine CreateSut() =>
        new(
            _repository,
            [_first.Provider, _second.Provider],
            TestProviderTypePolicies.Create(),
            _summarizer,
            _historyStore,
            new RecordingUsageRecorder(),
            TestHealthTrackers.Create(_health, _repository, new RecordingEventRecorder(), _clock),
            _clock,
            NullLogger<RoutingEngine>.Instance);

    private static GatewayPrompt Prompt() => new("hi", [new ChatMessage("user", "hi")], "", EffortLevel.Medium, false);

    private RoutingHistoryEntry Entry => Assert.Single(_recorded);

    // A prompt names no client-requested model, so there is nothing to match.
    [Fact]
    public async Task ModelMappings_DoNotApplyToPrompts()
    {
        _primary.UpdateModelMappings([new("model", "mapped")]);
        _first.Serves("model-a");

        await CreateSut().RouteAsync(Prompt());

        Assert.Equal(["model-a"], Entry.Attempts.Select(attempt => attempt.ModelId));
    }

    [Fact]
    public async Task Status403OnThePrimaryModel_IsServedByTheSameGatewaysFallback_WithoutSummarizing()
    {
        _first.Fails("model-a", HttpStatusCode.Forbidden);
        _first.Serves("model-b");

        var result = await CreateSut().RouteAsync(Prompt());

        Assert.Equal(_primary.Name, result.ServedByGatewayName);
        Assert.Equal("model-b", result.Response.ModelUsed);
        Assert.Equal(2, result.Attempts);
        Assert.Equal(["model-a", "model-b"], _first.ModelsAsked);
        Assert.Empty(_second.ModelsAsked);
        await _summarizer.DidNotReceiveWithAnyArgs().SummarizeAsync(default!, default!, default);
        Assert.Equal(["model-a", "model-b"], Entry.Attempts.Select(attempt => attempt.ModelId));
    }

    [Fact]
    public async Task IntermediateModelFailure_IsNotReportedToHealth()
    {
        _first.Fails("model-a", HttpStatusCode.TooManyRequests);
        _first.Serves("model-b");

        await CreateSut().RouteAsync(Prompt());

        Assert.Null(_health.Of(_primary.Id).LastFailureReason);
        Assert.Equal(0, _health.Of(_primary.Id).ConsecutiveFailures);
    }

    [Fact]
    public async Task Status401SkipsTheGatewaysFallbacks_SummarizesOnce_AndIsReported()
    {
        _first.Fails("model-a", HttpStatusCode.Unauthorized);

        var result = await CreateSut().RouteAsync(Prompt());

        Assert.Equal(_backup.Name, result.ServedByGatewayName);
        Assert.Equal(["model-a"], _first.ModelsAsked);
        Assert.Equal(["model-z"], _second.ModelsAsked);
        await _summarizer.Received(1).SummarizeAsync(Arg.Any<IReadOnlyList<ChatMessage>>(), "first-type", Arg.Any<CancellationToken>());
        Assert.Equal(1, _health.Of(_primary.Id).ConsecutiveFailures);
    }

    [Fact]
    public async Task EveryModelFailing_MovesOnToTheNextGateway_SummarizingOnlyThen_AndReportingOnlyTheLastFailure()
    {
        _first.Fails("model-a", HttpStatusCode.NotFound);
        _first.Fails("model-b", HttpStatusCode.TooManyRequests);
        _first.Fails("model-c", (HttpStatusCode)529);

        var result = await CreateSut().RouteAsync(Prompt());

        Assert.Equal(_backup.Name, result.ServedByGatewayName);
        Assert.Equal(4, result.Attempts);
        Assert.Equal(["model-a", "model-b", "model-c"], _first.ModelsAsked);
        Assert.All(_first.PromptsReceived, prompt => Assert.Single(prompt.Messages));
        Assert.Equal(2, Assert.Single(_second.PromptsReceived).Messages.Count);
        await _summarizer.Received(1).SummarizeAsync(Arg.Any<IReadOnlyList<ChatMessage>>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        Assert.Equal(["model-a", "model-b", "model-c", "model-z"], Entry.Attempts.Select(attempt => attempt.ModelId));
        Assert.Equal(1, _health.Of(_primary.Id).ConsecutiveFailures);
        Assert.Equal("returned 529", _health.Of(_primary.Id).LastFailureReason);
    }

    [Fact]
    public async Task Status400MentioningTheModel_TriesTheNextModel()
    {
        _first.Fails("model-a", HttpStatusCode.BadRequest, "unknown model");
        _first.Serves("model-b");

        var result = await CreateSut().RouteAsync(Prompt());

        Assert.Equal(_primary.Name, result.ServedByGatewayName);
        Assert.Equal(["model-a", "model-b"], _first.ModelsAsked);
    }

    [Fact]
    public async Task Status400NotAboutTheModel_GoesToTheNextGateway_WithoutAHealthReport()
    {
        _first.Fails("model-a", HttpStatusCode.BadRequest, "returned 400 (BadRequest)");

        var result = await CreateSut().RouteAsync(Prompt());

        Assert.Equal(_backup.Name, result.ServedByGatewayName);
        Assert.Equal(["model-a"], _first.ModelsAsked);
        Assert.Equal(0, _health.Of(_primary.Id).ConsecutiveFailures);
        Assert.Null(_health.Of(_primary.Id).LastFailureReason);
    }

    [Fact]
    public async Task EverythingFailing_ListsEachFailedModel()
    {
        _first.Fails("model-a", HttpStatusCode.NotFound);
        _first.Fails("model-b", HttpStatusCode.NotFound);
        _first.Fails("model-c", HttpStatusCode.InternalServerError);
        _second.Fails("model-z", HttpStatusCode.InternalServerError);

        var error = await Assert.ThrowsAsync<AllGatewaysFailedException>(() => CreateSut().RouteAsync(Prompt()));

        Assert.Equal(
            ["first-type (model-a): returned 404", "first-type (model-b): returned 404", "first-type (model-c): returned 500", "second-type: returned 500"],
            error.Failures);
    }

    /// <summary>Provider double: answers per model and records every prompt it received.</summary>
    private sealed class ScriptedProvider
    {
        private readonly Dictionary<string, Exception?> _scripts = [];
        private readonly List<GatewayPrompt> _prompts = [];

        public ScriptedProvider(string providerType)
        {
            Provider = Substitute.For<IGatewayProvider>();
            Provider.CanHandle(providerType).Returns(true);
            Provider.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>())
                .Returns(callInfo => Answer(callInfo.ArgAt<GatewayPrompt>(0)));
        }

        public IGatewayProvider Provider { get; }

        public IReadOnlyList<GatewayPrompt> PromptsReceived => _prompts;

        public IReadOnlyList<string> ModelsAsked => [.. _prompts.Select(prompt => prompt.ModelId)];

        public void Serves(string modelId) => _scripts[modelId] = null;

        public void Fails(string modelId, HttpStatusCode status, string? message = null) =>
            _scripts[modelId] = new TestProviderException(message ?? $"returned {(int)status}", status);

        private Task<GatewayResponse> Answer(GatewayPrompt prompt)
        {
            _prompts.Add(prompt);
            return _scripts[prompt.ModelId] is { } failure
                ? Task.FromException<GatewayResponse>(failure)
                : Task.FromResult(new GatewayResponse("ok", prompt.ModelId, 1));
        }
    }

    private sealed class TestProviderException(string message, HttpStatusCode? statusCode)
        : GatewayProviderException(message, statusCode);
}
