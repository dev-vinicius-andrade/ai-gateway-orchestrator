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
/// summarized context, in one pass. Inactive gateways (turned off, or their provider type
/// disabled in the server configuration) and gateways the circuit breaker marked down are
/// skipped and never appear in the attempts; every attempt's outcome is reported to the
/// gateway health tracker. Every routing that reaches the gateways (served or all failed) is
/// recorded in the routing history; recording failures are logged and never change the
/// outcome. Nothing is recorded when no gateway is available or the caller cancelled.
/// </summary>
public sealed class RoutingEngine(
    IGatewayConfigurationRepository configurationRepository,
    IEnumerable<IGatewayProvider> providers,
    IProviderTypePolicy providerTypePolicy,
    IContextSummarizer contextSummarizer,
    IRoutingHistoryStore historyStore,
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
        var currentPrompt = prompt;

        for (var index = 0; index < configurations.Count; index++)
        {
            var config = configurations[index];
            var outcome = await TrySingleProviderAsync(config, order: index + 1, currentPrompt, cancellationToken);
            attempts.Add(outcome.Attempt);
            await ReportHealthAsync(config, outcome, call, cancellationToken);

            if (outcome.Response is not null)
                return new RoutingRun(outcome.Response, config, attempts, failures);

            if (outcome.FailoverReason is null)
                continue;

            failures.Add(outcome.FailoverReason);
            currentPrompt = await BuildFallbackPromptAsync(currentPrompt, config.ProviderType, cancellationToken);
        }

        return new RoutingRun(Response: null, ServedBy: null, attempts, failures);
    }

    private async Task<ProviderOutcome> TrySingleProviderAsync(
        GatewayConfiguration config,
        int order,
        GatewayPrompt prompt,
        CancellationToken cancellationToken)
    {
        var provider = ResolveProvider(config.ProviderType);

        if (provider is null)
            return ProviderOutcome.NoProvider(order, config);

        try
        {
            var adaptedPrompt = AdaptPromptToConfig(prompt, config);
            var response = await provider.SendPromptAsync(adaptedPrompt, cancellationToken);
            return ProviderOutcome.Served(order, config, response);
        }
        catch (Exception ex)
        {
            return ProviderOutcome.Failed(order, config, ex);
        }
    }

    // Only the gateway's own trouble counts: no provider, a refused request (400/413) and the
    // caller going away say nothing about the gateway's health.
    private async Task ReportHealthAsync(
        GatewayConfiguration config,
        ProviderOutcome outcome,
        RelayCallContext call,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return;

        if (outcome.Response is not null)
            await healthTracker.ReportSuccessAsync(config, call, CancellationToken.None);
        else if (outcome.Failure is { } failure && !IsRequestRejection(failure))
            await healthTracker.ReportFailureAsync(config, DescribeFailure(failure), StatusOf(failure), call, CancellationToken.None);
    }

    private static bool IsRequestRejection(Exception failure) =>
        StatusOf(failure) is { } status && UpstreamFailoverPolicy.RejectsRequest(status);

    private static int? StatusOf(Exception failure) =>
        failure is GatewayProviderException { StatusCode: { } status } ? (int)status : null;

    private IGatewayProvider? ResolveProvider(string providerType) =>
        providers.FirstOrDefault(p => p.CanHandle(providerType));

    private static GatewayPrompt AdaptPromptToConfig(GatewayPrompt prompt, GatewayConfiguration config) =>
        prompt with
        {
            ModelId = config.ModelId,
            EffortLevel = config.EffortLevel,
            UltraMode = config.UltraMode,
            Credentials = config.Credentials,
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
        IReadOnlyList<string> Failures)
    {
        public RoutingHistoryEntry ToHistoryEntry(DateTimeOffset occurredAt, TimeSpan duration) =>
            (Response, ServedBy) is ({ } response, { } servedBy)
                ? RoutingHistoryEntry.Served(occurredAt, duration, Attempts, servedBy, response)
                : RoutingHistoryEntry.Failed(occurredAt, duration, Attempts);

        public RoutingResult? ToResult(Guid? historyEntryId) =>
            (Response, ServedBy) is ({ } response, { } servedBy)
                ? new RoutingResult(response, servedBy.Name, Attempts.Count, historyEntryId)
                : null;
    }

    private sealed record ProviderOutcome(RoutingAttempt Attempt, GatewayResponse? Response, string? FailoverReason, Exception? Failure = null)
    {
        public static ProviderOutcome Served(int order, GatewayConfiguration config, GatewayResponse response) =>
            new(RoutingAttempt.Success(order, config), response, FailoverReason: null);

        // No provider: recorded as a failed attempt but not a failover (no summarization),
        // and not listed in AllGatewaysFailedException.Failures.
        public static ProviderOutcome NoProvider(int order, GatewayConfiguration config) =>
            new(RoutingAttempt.Failure(order, config, $"no provider for type '{config.ProviderType}'"), Response: null, FailoverReason: null);

        public static ProviderOutcome Failed(int order, GatewayConfiguration config, Exception exception) =>
            new(RoutingAttempt.Failure(order, config, DescribeFailure(exception)), Response: null, $"{config.ProviderType}: {exception.Message}", exception);
    }
}
