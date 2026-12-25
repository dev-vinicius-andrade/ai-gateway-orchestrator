using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Application.Services.Relay;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using Microsoft.Extensions.Logging;

namespace AiGatewayOrchestrator.Application.Services;

/// <summary>
/// Routes a prompt through the active gateways in priority order, failing over with a
/// summarized context, in one pass. Each gateway is tried with its primary model, then with its
/// fallback models in order while the failures are model-level (<see cref="ModelFailoverPolicy"/>);
/// the context is summarized only when routing moves on to another gateway. Inactive gateways
/// (turned off, or their provider type disabled in the server configuration) and gateways the
/// circuit breaker marked down are skipped and never appear in the attempts; every attempt's
/// outcome is reported to the gateway health tracker, except refused requests and model-level
/// failures on a model that is not the gateway's last one. Every routing that reaches the gateways (served or all failed) is
/// recorded in the routing history; recording failures are logged and never change the
/// outcome. Nothing is recorded when no gateway is available or the caller cancelled. The
/// tokens each attempt reported go to the usage recorder as soon as the attempt ends.
/// </summary>
public sealed class RoutingEngine(
    IGatewayConfigurationRepository configurationRepository,
    IEnumerable<IGatewayProvider> providers,
    IProviderTypePolicy providerTypePolicy,
    IContextSummarizer contextSummarizer,
    IRoutingHistoryStore historyStore,
    IGatewayUsageRecorder usageRecorder,
    IGatewayHealthTracker healthTracker,
    TimeProvider timeProvider,
    ILogger<RoutingEngine> logger) : IRoutingEngine
{
    public async Task<RoutingResult> RouteAsync(GatewayPrompt prompt, CancellationToken cancellationToken = default)
    {
        var occurredAt = timeProvider.GetUtcNow();
        var startedAt = timeProvider.GetTimestamp();
        var call = RelayCallContext.Unattributed(Guid.CreateVersion7(occurredAt));

        var configurations = await LoadConfigurationsAsync(cancellationToken);
        var activeConfigurations = SelectActive(configurations);
        EnsureAnyActive(configurations, activeConfigurations);
        var board = await healthTracker.GetBoardAsync(cancellationToken);
        var upConfigurations = SelectUp(activeConfigurations, board);
        var run = await TryProvidersInPriorityOrderAsync(upConfigurations, prompt, call, cancellationToken);
        var historyEntryId = await RecordHistoryAsync(run.ToHistoryEntry(occurredAt, timeProvider.GetElapsedTime(startedAt)), cancellationToken);

        return run.ToResult(historyEntryId) ?? throw new AllGatewaysFailedException(run.Failures);
    }

    private Task<IReadOnlyList<GatewayConfiguration>> LoadConfigurationsAsync(CancellationToken cancellationToken) =>
        configurationRepository.GetAllOrderedByPriorityAsync(cancellationToken);

    private IReadOnlyList<GatewayConfiguration> SelectActive(IReadOnlyList<GatewayConfiguration> configurations) =>
        configurations.Where(configuration => providerTypePolicy.IsActive(configuration)).ToList();

    private static void EnsureAnyActive(
        IReadOnlyList<GatewayConfiguration> configurations,
        IReadOnlyList<GatewayConfiguration> activeConfigurations)
    {
        if (configurations.Count == 0)
            throw new NoGatewaysConfiguredException();

        if (activeConfigurations.Count == 0)
            throw NoGatewaysConfiguredException.AllDisabled(configurations.Count);
    }

    // Down gateways are skipped; when every active one is down the prompt is refused at once.
    private static IReadOnlyList<GatewayConfiguration> SelectUp(
        IReadOnlyList<GatewayConfiguration> activeConfigurations,
        GatewayHealthBoard board)
    {
        var up = activeConfigurations.Where(configuration => !board.IsDown(configuration.Id)).ToList();
        if (up.Count == 0 && board.EarliestBackAt(activeConfigurations) is { } nextBackAt)
            throw NoGatewaysConfiguredException.AllDown(activeConfigurations.Count, nextBackAt);

        return up;
    }

    private async Task<RoutingRun> TryProvidersInPriorityOrderAsync(
        IReadOnlyList<GatewayConfiguration> configurations,
        GatewayPrompt prompt,
        RelayCallContext call,
        CancellationToken cancellationToken)
    {
        var attempts = new List<RoutingAttempt>();
        var failures = new List<string>();
        var usage = TokenUsage.None;
        var currentPrompt = prompt;

        foreach (var config in configurations)
        {
            var gateway = await TryGatewayModelsAsync(config, firstOrder: attempts.Count + 1, currentPrompt, call, cancellationToken);
            attempts.AddRange(gateway.Attempts);
            failures.AddRange(gateway.Failures);
            usage = usage.Plus(gateway.Usage);

            if (gateway.Response is not null)
                return new RoutingRun(gateway.Response, config, attempts, failures, usage);

            if (gateway.FailedOver)
                currentPrompt = await BuildFallbackPromptAsync(currentPrompt, config.ProviderType, cancellationToken);
        }

        return new RoutingRun(Response: null, ServedBy: null, attempts, failures, usage);
    }

    // The gateway's models in order, until one serves the prompt or a failure is not about the model.
    private async Task<GatewayOutcome> TryGatewayModelsAsync(
        GatewayConfiguration config,
        int firstOrder,
        GatewayPrompt prompt,
        RelayCallContext call,
        CancellationToken cancellationToken)
    {
        if (ResolveProvider(config.ProviderType) is not { } provider)
            return GatewayOutcome.From([ProviderOutcome.NoProvider(firstOrder, config)]);

        var outcomes = new List<ProviderOutcome>();
        foreach (var candidate in GatewayModelCandidate.ListFor(config))
        {
            var outcome = await TrySingleModelAsync(provider, candidate, firstOrder + outcomes.Count, prompt, cancellationToken);
            outcomes.Add(outcome);
            usageRecorder.RecordAttempt(config, candidate.ModelId, outcome.Usage, served: outcome.Response is not null);
            await ReportHealthAsync(candidate, outcome, call, cancellationToken);
            if (!outcome.MovesToNextModel)
                break;
        }

        return GatewayOutcome.From(outcomes);
    }

    private static async Task<ProviderOutcome> TrySingleModelAsync(
        IGatewayProvider provider,
        GatewayModelCandidate candidate,
        int order,
        GatewayPrompt prompt,
        CancellationToken cancellationToken)
    {
        try
        {
            var adaptedPrompt = AdaptPromptToCandidate(prompt, candidate);
            var response = await provider.SendPromptAsync(adaptedPrompt, cancellationToken);
            return ProviderOutcome.Served(order, candidate, response);
        }
        catch (Exception ex)
        {
            return ProviderOutcome.Failed(order, candidate, ex);
        }
    }

    // Only the gateway's own trouble counts: no provider, a refused request (400/413), a
    // model-level failure while the gateway has models left to try, and the caller going away
    // say nothing about the gateway's health.
    private async Task ReportHealthAsync(
        GatewayModelCandidate candidate,
        ProviderOutcome outcome,
        RelayCallContext call,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return;

        if (outcome.Response is not null)
            await healthTracker.ReportSuccessAsync(candidate.Gateway, call, CancellationToken.None);
        else if (outcome is { Failure: { } failure, Step: { } step } && ModelFailoverPolicy.CountsAgainstGateway(step, candidate.IsLastModel))
            await healthTracker.ReportFailureAsync(candidate.Gateway, DescribeFailure(failure), StatusOf(failure), call, CancellationToken.None);
    }

    private static int? StatusOf(Exception failure) =>
        failure is GatewayProviderException { StatusCode: { } status } ? (int)status : null;

    private IGatewayProvider? ResolveProvider(string providerType) =>
        providers.FirstOrDefault(p => p.CanHandle(providerType));

    private static GatewayPrompt AdaptPromptToCandidate(GatewayPrompt prompt, GatewayModelCandidate candidate) =>
        prompt with
        {
            ModelId = candidate.ModelId,
            EffortLevel = candidate.Gateway.EffortLevel,
            UltraMode = candidate.Gateway.UltraMode,
            Credentials = candidate.Gateway.Credentials,
        };

    private async Task<GatewayPrompt> BuildFallbackPromptAsync(
        GatewayPrompt currentPrompt,
        string failedProviderType,
        CancellationToken cancellationToken)
    {
        var summarizedMessages = await contextSummarizer.SummarizeAsync(
            currentPrompt.Messages,
            failedProviderType,
            cancellationToken);

        return currentPrompt with { Messages = summarizedMessages };
    }

    // History is best effort: a failing store must never replace the prompt's own outcome.
    // Returns the recorded entry's id, or null when nothing was recorded.
    private async Task<Guid?> RecordHistoryAsync(RoutingHistoryEntry entry, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return null;

        try
        {
            await historyStore.AddAsync(entry, cancellationToken);
            return entry.Id;
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Recording routing history entry {RoutingHistoryEntryId} failed; the prompt outcome is unaffected",
                entry.Id);
            return null;
        }
    }

    // Provider exception messages are credential-free by contract; anything else may carry
    // hosts, URLs or secrets, so history only keeps its type name.
    private static string DescribeFailure(Exception exception) => exception switch
    {
        GatewayProviderException provider => provider.Message,
        OperationCanceledException => "timed out",
        _ => $"unexpected error ({exception.GetType().Name})",
    };

    private sealed record RoutingRun(
        GatewayResponse? Response,
        GatewayConfiguration? ServedBy,
        IReadOnlyList<RoutingAttempt> Attempts,
        IReadOnlyList<string> Failures,
        TokenUsage Usage)
    {
        public RoutingHistoryEntry ToHistoryEntry(DateTimeOffset occurredAt, TimeSpan duration) =>
            (Response, ServedBy) is ({ } response, { } servedBy)
                ? RoutingHistoryEntry.Served(occurredAt, duration, Attempts, servedBy, response, usage: Usage)
                : RoutingHistoryEntry.Failed(occurredAt, duration, Attempts, usage: Usage);

        public RoutingResult? ToResult(Guid? historyEntryId) =>
            (Response, ServedBy) is ({ } response, { } servedBy)
                ? new RoutingResult(response, servedBy.Name, Attempts.Count, historyEntryId)
                : null;
    }

    /// <summary>
    /// One attempt (gateway, model). <see cref="Step"/> says where routing goes after a failure;
    /// the provider message stands in for the response body when classifying a 400.
    /// </summary>
    private sealed record ProviderOutcome(
        RoutingAttempt Attempt,
        GatewayResponse? Response,
        string? FailoverReason,
        Exception? Failure = null,
        FailoverStep? Step = null)
    {
        public bool MovesToNextModel => Step is FailoverStep.NextModel;

        /// <summary>Tokens the provider reported for this attempt, also when it failed with an empty reply.</summary>
        public TokenUsage Usage => Response?.Usage ?? (Failure as GatewayProviderException)?.Usage ?? TokenUsage.None;

        public static ProviderOutcome Served(int order, GatewayModelCandidate candidate, GatewayResponse response) =>
            new(RoutingAttempt.Success(order, candidate.Gateway, candidate.ModelId), response, FailoverReason: null);

        // No provider: recorded as a failed attempt but not a failover (no summarization),
        // and not listed in AllGatewaysFailedException.Failures. No model was sent.
        public static ProviderOutcome NoProvider(int order, GatewayConfiguration config) =>
            new(RoutingAttempt.Failure(order, config, $"no provider for type '{config.ProviderType}'"), Response: null, FailoverReason: null);

        public static ProviderOutcome Failed(int order, GatewayModelCandidate candidate, Exception exception) =>
            new(
                RoutingAttempt.Failure(order, candidate.Gateway, DescribeFailure(exception), candidate.ModelId),
                Response: null,
                FailoverReasonOf(candidate, exception),
                exception,
                ModelFailoverPolicy.Classify(StatusOf(exception), exception.Message));

        private static string FailoverReasonOf(GatewayModelCandidate candidate, Exception exception) =>
            candidate.HasAlternatives
                ? $"{candidate.Gateway.ProviderType} ({candidate.ModelId}): {exception.Message}"
                : $"{candidate.Gateway.ProviderType}: {exception.Message}";
    }

    /// <summary>
    /// Every attempt made on one gateway. <see cref="FailedOver"/> is true when its last attempt
    /// failed in a way that moves routing to the next gateway with a summarized context.
    /// </summary>
    private sealed record GatewayOutcome(
        IReadOnlyList<RoutingAttempt> Attempts,
        IReadOnlyList<string> Failures,
        GatewayResponse? Response,
        bool FailedOver,
        TokenUsage Usage)
    {
        public static GatewayOutcome From(IReadOnlyList<ProviderOutcome> outcomes)
        {
            var last = outcomes[^1];
            return new GatewayOutcome(
                [.. outcomes.Select(outcome => outcome.Attempt)],
                [.. outcomes.Select(outcome => outcome.FailoverReason).OfType<string>()],
                last.Response,
                FailedOver: last.Response is null && last.FailoverReason is not null,
                outcomes.Aggregate(TokenUsage.None, (total, outcome) => total.Plus(outcome.Usage)));
        }
    }
}
