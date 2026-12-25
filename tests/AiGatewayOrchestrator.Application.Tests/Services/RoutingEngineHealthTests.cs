using System.Net;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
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

/// <summary>Prompt routing and the circuit breaker: one pass, down gateways skipped, outcomes reported.</summary>
public sealed class RoutingEngineHealthTests
{
    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly IContextSummarizer _summarizer = Substitute.For<IContextSummarizer>();
    private readonly InMemoryGatewayHealthRepository _health = new();
    private readonly RecordingEventRecorder _events = new();
    private readonly ManualTimeProvider _clock = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
    private readonly IGatewayProvider _first = Provider("first-type");
    private readonly IGatewayProvider _second = Provider("second-type");
    private readonly GatewayConfiguration _primary = Config("first-type", 1);
    private readonly GatewayConfiguration _backup = Config("second-type", 2);

    public RoutingEngineHealthTests()
    {
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>()).Returns([_primary, _backup]);
        _summarizer.SummarizeAsync(Arg.Any<IReadOnlyList<ChatMessage>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.ArgAt<IReadOnlyList<ChatMessage>>(0));
        _second.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>()).Returns(new GatewayResponse("ok", "m", 1));
    }

    private static IGatewayProvider Provider(string providerType)
    {
        var provider = Substitute.For<IGatewayProvider>();
        provider.CanHandle(providerType).Returns(true);
        return provider;
    }

    private static GatewayConfiguration Config(string providerType, int priority) =>
        GatewayConfiguration.Create($"config-{providerType}", providerType, Priority.From(priority), "m", EffortLevel.Medium, false, new Dictionary<string, string>());

    private RoutingEngine CreateSut() =>
        new(
            _repository,
            [_first, _second],
            TestProviderTypePolicies.Create(),
            _summarizer,
            Substitute.For<IRoutingHistoryStore>(),
            new RecordingUsageRecorder(),
            TestHealthTrackers.Create(_health, _repository, _events, _clock),
            _clock,
            NullLogger<RoutingEngine>.Instance);

    private static GatewayPrompt Prompt() => new("hi", [new ChatMessage("user", "hi")], "m", EffortLevel.Medium, false);

    private void MarkDown(GatewayConfiguration gateway, TimeSpan forHowLong) =>
        _health.Put(GatewayHealth.Rehydrate(gateway.Id, 0, 1, _clock.GetUtcNow() + forHowLong, _clock.GetUtcNow(), _clock.GetUtcNow(), "HTTP 529", null, 0, 0));

    [Fact]
    public async Task DownGateway_IsSkipped_AndNotListedInTheAttempts()
    {
        MarkDown(_primary, TimeSpan.FromMinutes(1));

        var result = await CreateSut().RouteAsync(Prompt());

        Assert.Equal(_backup.Name, result.ServedByGatewayName);
        Assert.Equal(1, result.Attempts);
        await _first.DidNotReceiveWithAnyArgs().SendPromptAsync(default!, default);
    }

    [Fact]
    public async Task EveryActiveGatewayDown_IsRefusedAtOnce_NamingWhenTheFirstIsBack()
    {
        MarkDown(_primary, TimeSpan.FromMinutes(5));
        MarkDown(_backup, TimeSpan.FromMinutes(1));

        var error = await Assert.ThrowsAsync<NoGatewaysConfiguredException>(() => CreateSut().RouteAsync(Prompt()));

        Assert.Equal(
            "No gateway available: all 2 active gateways are marked down after repeated failures; the next one is back at 12:01:00 UTC.",
            error.Message);
    }

    [Fact]
    public async Task GatewayFailure_IsReported_AndSuccessClearsTheStreak()
    {
        _first.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TestProviderException("gateway returned 503", HttpStatusCode.ServiceUnavailable));

        await CreateSut().RouteAsync(Prompt());

        Assert.Equal(1, _health.Of(_primary.Id).ConsecutiveFailures);
        Assert.Equal("gateway returned 503", _health.Of(_primary.Id).LastFailureReason);
        Assert.Equal(_clock.GetUtcNow(), _health.Of(_backup.Id).LastSuccessAt);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge)]
    public async Task RejectedRequest_IsNotCountedAgainstTheGateway(HttpStatusCode status)
    {
        _first.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TestProviderException("bad request", status));

        await CreateSut().RouteAsync(Prompt());

        Assert.Equal(0, _health.Of(_primary.Id).ConsecutiveFailures);
    }

    [Fact]
    public async Task HealthEvents_OfPromptRouting_AreRecordedUnderTheUnknownSession()
    {
        _health.Put(GatewayHealth.Rehydrate(_primary.Id, 9, 0, null, null, null, "HTTP 529", null, 0, 0));
        _first.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TestProviderException("gateway returned 529", (HttpStatusCode)529));

        await CreateSut().RouteAsync(Prompt());

        var down = Assert.Single(_events.OfKind(RelayEventKinds.GatewayDown));
        Assert.Equal(SessionKeys.Unknown, down.SessionKey);
    }

    private sealed class TestProviderException(string message, HttpStatusCode? statusCode = null)
        : GatewayProviderException(message, statusCode);
}
