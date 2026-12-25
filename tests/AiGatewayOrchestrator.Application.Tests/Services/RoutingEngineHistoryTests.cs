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

public sealed class RoutingEngineHistoryTests
{
    private const string Secret = "sk-very-secret-credential";

    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly IContextSummarizer _summarizer = Substitute.For<IContextSummarizer>();
    private readonly IRoutingHistoryStore _historyStore = Substitute.For<IRoutingHistoryStore>();
    private readonly List<IGatewayProvider> _providers = [];
    private readonly List<RoutingHistoryEntry> _recorded = [];

    public RoutingEngineHistoryTests()
    {
        _historyStore
            .When(store => store.AddAsync(Arg.Any<RoutingHistoryEntry>(), Arg.Any<CancellationToken>()))
            .Do(callInfo => _recorded.Add(callInfo.ArgAt<RoutingHistoryEntry>(0)));
        _summarizer.SummarizeAsync(Arg.Any<IReadOnlyList<ChatMessage>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.ArgAt<IReadOnlyList<ChatMessage>>(0));
    }

    private string? _enabledProviderTypes;

    private RoutingEngine CreateSut() =>
        new(_repository, _providers, TestProviderTypePolicies.Create(_enabledProviderTypes), _summarizer, _historyStore, new RecordingUsageRecorder(), TestHealthTrackers.AllUp(), TimeProvider.System, NullLogger<RoutingEngine>.Instance);

    private static GatewayPrompt CreatePrompt() =>
        new("secret prompt text", [new ChatMessage("user", "secret prompt text")], "model-1", EffortLevel.Medium, false);

    private static GatewayConfiguration CreateConfig(string providerType, int priority, string name) =>
        GatewayConfiguration.Create(
            name,
            providerType,
            Priority.From(priority),
            $"model-{providerType}",
            EffortLevel.Medium,
            false,
            new Dictionary<string, string> { ["apiKey"] = Secret });

    private void UseConfigurations(params GatewayConfiguration[] configurations) =>
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>())
            .Returns(configurations.ToList());

    private IGatewayProvider AddProvider(string providerType, GatewayResponse response)
    {
        var provider = Substitute.For<IGatewayProvider>();
        provider.CanHandle(providerType).Returns(true);
        provider.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>()).Returns(response);
        _providers.Add(provider);
        return provider;
    }

    private IGatewayProvider AddFailingProvider(string providerType, Exception exception)
    {
        var provider = Substitute.For<IGatewayProvider>();
        provider.CanHandle(providerType).Returns(true);
        provider.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>()).ThrowsAsync(exception);
        _providers.Add(provider);
        return provider;
    }

    [Fact]
    public async Task RouteAsync_CleanSuccess_RecordsOneSucceededAttempt()
    {
        var config = CreateConfig("openai", 1, "Primary");
        UseConfigurations(config);
        AddProvider("openai", new GatewayResponse("secret answer", "gpt-4o", 42));
        var before = DateTimeOffset.UtcNow;

        await CreateSut().RouteAsync(CreatePrompt());

        var entry = Assert.Single(_recorded);
        Assert.Equal(RoutingOutcome.Succeeded, entry.Outcome);
        Assert.Equal(config.Id, entry.ServedByGatewayId);
        Assert.Equal("Primary", entry.ServedByGatewayName);
        Assert.Equal("gpt-4o", entry.ModelUsed);
        Assert.Equal(42, entry.TokensUsed);
        Assert.True(entry.DurationMs >= 0);
        Assert.InRange(entry.OccurredAt, before.AddSeconds(-1), DateTimeOffset.UtcNow.AddSeconds(1));
        Assert.Equal(TimeSpan.Zero, entry.OccurredAt.Offset);
        var attempt = Assert.Single(entry.Attempts);
        Assert.Equal(new RoutingAttempt(1, config.Id, "Primary", "openai", true, null, "model-openai"), attempt);
    }

    [Fact]
    public async Task RouteAsync_InactiveGateways_NeverAppearInTheAttempts()
    {
        _enabledProviderTypes = "openai";
        var turnedOff = CreateConfig("openai", 1, "TurnedOff");
        turnedOff.Disable();
        var typeDisabled = CreateConfig("anthropic", 2, "TypeDisabled");
        var active = CreateConfig("openai", 3, "Active");
        UseConfigurations(turnedOff, typeDisabled, active);
        AddProvider("anthropic", new GatewayResponse("wrong", "claude", 1));
        AddProvider("openai", new GatewayResponse("answer", "gpt-4o", 5));

        await CreateSut().RouteAsync(CreatePrompt());

        var entry = Assert.Single(_recorded);
        var attempt = Assert.Single(entry.Attempts);
        Assert.Equal(new RoutingAttempt(1, active.Id, "Active", "openai", true, null, "model-openai"), attempt);
    }

    [Fact]
    public async Task RouteAsync_Failover_RecordsAttemptsInOrderTried()
    {
        var first = CreateConfig("anthropic", 1, "First");
        var second = CreateConfig("openai", 2, "Second");
        UseConfigurations(first, second);
        AddFailingProvider("anthropic", new TestProviderException("Anthropic subscription gateway returned HTTP 529"));
        AddProvider("openai", new GatewayResponse("answer", "gpt-4o", 5));

        await CreateSut().RouteAsync(CreatePrompt());

        var entry = Assert.Single(_recorded);
        Assert.Equal(RoutingOutcome.Succeeded, entry.Outcome);
        Assert.Equal(second.Id, entry.ServedByGatewayId);
        Assert.Equal("Second", entry.ServedByGatewayName);
        Assert.Collection(
            entry.Attempts,
            attempt => Assert.Equal(new RoutingAttempt(1, first.Id, "First", "anthropic", false, "Anthropic subscription gateway returned HTTP 529", "model-anthropic"), attempt),
            attempt => Assert.Equal(new RoutingAttempt(2, second.Id, "Second", "openai", true, null, "model-openai"), attempt));
    }

    [Fact]
    public async Task RouteAsync_AllFail_RecordsFailedEntryAndRethrowsOriginalException()
    {
        var first = CreateConfig("anthropic", 1, "First");
        var second = CreateConfig("openai", 2, "Second");
        UseConfigurations(first, second);
        AddFailingProvider("anthropic", new TestProviderException("first down"));
        AddFailingProvider("openai", new TestProviderException("second down"));

        var ex = await Assert.ThrowsAsync<AllGatewaysFailedException>(() => CreateSut().RouteAsync(CreatePrompt()));

        Assert.Equal(["anthropic: first down", "openai: second down"], ex.Failures);
        var entry = Assert.Single(_recorded);
        Assert.Equal(RoutingOutcome.Failed, entry.Outcome);
        Assert.Null(entry.ServedByGatewayId);
        Assert.Null(entry.ServedByGatewayName);
        Assert.Null(entry.ModelUsed);
        Assert.Null(entry.TokensUsed);
        Assert.True(entry.DurationMs >= 0);
        Assert.Equal([1, 2], entry.Attempts.Select(a => a.Order));
        Assert.All(entry.Attempts, attempt => Assert.False(attempt.Succeeded));
        Assert.Equal(["first down", "second down"], entry.Attempts.Select(a => a.FailureMessage));
    }

    [Fact]
    public async Task RouteAsync_ConfigurationWithoutProvider_RecordedAsFailedAttemptWithoutSummarization()
    {
        var orphan = CreateConfig("unknown-type", 1, "Orphan");
        var served = CreateConfig("openai", 2, "Served");
        UseConfigurations(orphan, served);
        AddProvider("openai", new GatewayResponse("answer", "gpt-4o", 5));

        await CreateSut().RouteAsync(CreatePrompt());

        var entry = Assert.Single(_recorded);
        Assert.Collection(
            entry.Attempts,
            attempt => Assert.Equal(new RoutingAttempt(1, orphan.Id, "Orphan", "unknown-type", false, "no provider for type 'unknown-type'"), attempt),
            attempt => Assert.Equal(new RoutingAttempt(2, served.Id, "Served", "openai", true, null, "model-openai"), attempt));
        await _summarizer.DidNotReceiveWithAnyArgs().SummarizeAsync(default!, default!, default);
    }

    [Fact]
    public async Task RouteAsync_OnlyConfigurationsWithoutProvider_RecordsFailedEntryAndKeepsFailuresEmpty()
    {
        var orphan = CreateConfig("unknown-type", 1, "Orphan");
        UseConfigurations(orphan);

        var ex = await Assert.ThrowsAsync<AllGatewaysFailedException>(() => CreateSut().RouteAsync(CreatePrompt()));

        Assert.Empty(ex.Failures);
        var entry = Assert.Single(_recorded);
        Assert.Equal(RoutingOutcome.Failed, entry.Outcome);
        Assert.Equal("no provider for type 'unknown-type'", Assert.Single(entry.Attempts).FailureMessage);
    }

    [Fact]
    public async Task RouteAsync_NoConfigurations_RecordsNothing()
    {
        UseConfigurations();

        await Assert.ThrowsAsync<NoGatewaysConfiguredException>(() => CreateSut().RouteAsync(CreatePrompt()));

        await _historyStore.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task RouteAsync_CallerCancelledDuringProviderCall_RecordsNothing()
    {
        using var cts = new CancellationTokenSource();
        UseConfigurations(CreateConfig("openai", 1, "Only"));
        var provider = Substitute.For<IGatewayProvider>();
        provider.CanHandle("openai").Returns(true);
        provider.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>())
            .Returns<Task<GatewayResponse>>(_ =>
            {
                cts.Cancel();
                throw new OperationCanceledException(cts.Token);
            });
        _providers.Add(provider);

        await Assert.ThrowsAnyAsync<Exception>(() => CreateSut().RouteAsync(CreatePrompt(), cts.Token));

        await _historyStore.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task RouteAsync_CallerCancelledWhileSummarizing_PropagatesCancellationAndRecordsNothing()
    {
        using var cts = new CancellationTokenSource();
        UseConfigurations(CreateConfig("anthropic", 1, "First"), CreateConfig("openai", 2, "Second"));
        AddFailingProvider("anthropic", new TestProviderException("down"));
        AddProvider("openai", new GatewayResponse("answer", "gpt-4o", 5));
        _summarizer.SummarizeAsync(Arg.Any<IReadOnlyList<ChatMessage>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyList<ChatMessage>>>(_ =>
            {
                cts.Cancel();
                throw new OperationCanceledException(cts.Token);
            });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateSut().RouteAsync(CreatePrompt(), cts.Token));

        await _historyStore.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task RouteAsync_HistoryStoreThrowsOnSuccess_StillReturnsResponse()
    {
        UseConfigurations(CreateConfig("openai", 1, "Only"));
        var expected = new GatewayResponse("answer", "gpt-4o", 5);
        AddProvider("openai", expected);
        _historyStore.AddAsync(Arg.Any<RoutingHistoryEntry>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("database down"));

        var result = await CreateSut().RouteAsync(CreatePrompt());

        Assert.Same(expected, result.Response);
        Assert.Null(result.HistoryEntryId);
        Assert.Equal("Only", result.ServedByGatewayName);
        Assert.Equal(1, result.Attempts);
    }

    [Fact]
    public async Task RouteAsync_Served_ReturnsRecordedHistoryEntryIdAndAttemptCount()
    {
        var first = CreateConfig("anthropic", 1, "First");
        var second = CreateConfig("openai", 2, "Second");
        UseConfigurations(first, second);
        AddFailingProvider("anthropic", new TestProviderException("down"));
        AddProvider("openai", new GatewayResponse("answer", "gpt-4o", 5));

        var result = await CreateSut().RouteAsync(CreatePrompt());

        var entry = Assert.Single(_recorded);
        Assert.Equal(entry.Id, result.HistoryEntryId);
        Assert.Equal("Second", result.ServedByGatewayName);
        Assert.Equal(2, result.Attempts);
    }

    [Fact]
    public async Task RouteAsync_HistoryStoreThrowsOnFailure_StillThrowsAllGatewaysFailed()
    {
        UseConfigurations(CreateConfig("openai", 1, "Only"));
        AddFailingProvider("openai", new TestProviderException("down"));
        _historyStore.AddAsync(Arg.Any<RoutingHistoryEntry>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("database down"));

        var ex = await Assert.ThrowsAsync<AllGatewaysFailedException>(() => CreateSut().RouteAsync(CreatePrompt()));

        Assert.Equal(["openai: down"], ex.Failures);
    }

    [Fact]
    public async Task RouteAsync_HistoryStoreThrowsSynchronously_StillReturnsResponse()
    {
        UseConfigurations(CreateConfig("openai", 1, "Only"));
        var expected = new GatewayResponse("answer", "gpt-4o", 5);
        AddProvider("openai", expected);
        _historyStore.AddAsync(Arg.Any<RoutingHistoryEntry>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("database down"));

        var result = await CreateSut().RouteAsync(CreatePrompt());

        Assert.Same(expected, result.Response);
        Assert.Null(result.HistoryEntryId);
    }

    [Fact]
    public async Task RouteAsync_LongProviderMessage_TruncatedTo500Characters()
    {
        UseConfigurations(CreateConfig("openai", 1, "Only"));
        AddFailingProvider("openai", new TestProviderException(new string('x', 1200)));

        await Assert.ThrowsAsync<AllGatewaysFailedException>(() => CreateSut().RouteAsync(CreatePrompt()));

        var message = Assert.Single(Assert.Single(_recorded).Attempts).FailureMessage;
        Assert.Equal(new string('x', 500), message);
    }

    [Fact]
    public async Task RouteAsync_NonProviderException_RecordsTypeNameOnlyAndNoSecrets()
    {
        UseConfigurations(CreateConfig("openai", 1, "Only"));
        AddFailingProvider("openai", new InvalidOperationException($"request to https://host.test failed with {Secret}"));

        await Assert.ThrowsAsync<AllGatewaysFailedException>(() => CreateSut().RouteAsync(CreatePrompt()));

        var attempt = Assert.Single(Assert.Single(_recorded).Attempts);
        Assert.Equal("unexpected error (InvalidOperationException)", attempt.FailureMessage);
    }

    [Fact]
    public async Task RouteAsync_RecordedEntryHoldsNoPromptResponseOrCredentials()
    {
        UseConfigurations(CreateConfig("openai", 1, "Only"));
        AddProvider("openai", new GatewayResponse("secret answer", "gpt-4o", 5));

        await CreateSut().RouteAsync(CreatePrompt());

        var serialized = System.Text.Json.JsonSerializer.Serialize(Assert.Single(_recorded));
        Assert.DoesNotContain("secret prompt text", serialized);
        Assert.DoesNotContain("secret answer", serialized);
        Assert.DoesNotContain(Secret, serialized);
    }

    [Fact]
    public async Task RouteAsync_ForwardsCancellationTokenToHistoryStore()
    {
        using var cts = new CancellationTokenSource();
        UseConfigurations(CreateConfig("openai", 1, "Only"));
        AddProvider("openai", new GatewayResponse("answer", "gpt-4o", 5));

        await CreateSut().RouteAsync(CreatePrompt(), cts.Token);

        await _historyStore.Received(1).AddAsync(Arg.Any<RoutingHistoryEntry>(), cts.Token);
    }

    private sealed class TestProviderException(string message) : GatewayProviderException(message);
}
