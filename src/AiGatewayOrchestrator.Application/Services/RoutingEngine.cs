using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.Services;

public sealed class RoutingEngine(
    IGatewayConfigurationRepository configurationRepository,
    IEnumerable<IGatewayProvider> providers,
    IContextSummarizer contextSummarizer) : IRoutingEngine
{
    public async Task<GatewayResponse> RouteAsync(GatewayPrompt prompt, CancellationToken cancellationToken = default)
    {
        var configurations = await LoadConfigurationsAsync(cancellationToken);
        EnsureAnyConfigured(configurations);
        return await TryProvidersInPriorityOrderAsync(configurations, prompt, cancellationToken);
    }

    private Task<IReadOnlyList<GatewayConfiguration>> LoadConfigurationsAsync(CancellationToken cancellationToken) =>
        configurationRepository.GetAllOrderedByPriorityAsync(cancellationToken);

    private static void EnsureAnyConfigured(IReadOnlyList<GatewayConfiguration> configurations)
    {
        if (configurations.Count == 0)
            throw new NoGatewaysConfiguredException();
    }

    private async Task<GatewayResponse> TryProvidersInPriorityOrderAsync(
        IReadOnlyList<GatewayConfiguration> configurations,
        GatewayPrompt prompt,
        CancellationToken cancellationToken)
    {
        var failures = new List<string>();
        var currentPrompt = prompt;

        foreach (var config in configurations)
        {
            var outcome = await TrySingleProviderAsync(config, currentPrompt, cancellationToken);

            if (outcome.Response is not null)
                return outcome.Response;

            if (outcome.FailureMessage is null)
                continue;

            failures.Add(outcome.FailureMessage);
            currentPrompt = await BuildFallbackPromptAsync(currentPrompt, config.ProviderType, cancellationToken);
        }

        throw new AllGatewaysFailedException(failures);
    }

    private async Task<ProviderOutcome> TrySingleProviderAsync(
        GatewayConfiguration config,
        GatewayPrompt prompt,
        CancellationToken cancellationToken)
    {
        var provider = ResolveProvider(config.ProviderType);

        if (provider is null)
            return ProviderOutcome.NoProvider;

        try
        {
            var adaptedPrompt = AdaptPromptToConfig(prompt, config);
            var response = await provider.SendPromptAsync(adaptedPrompt, cancellationToken);
            return new ProviderOutcome(response, null);
        }
        catch (Exception ex)
        {
            return new ProviderOutcome(null, $"{config.ProviderType}: {ex.Message}");
        }
    }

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

    private sealed record ProviderOutcome(GatewayResponse? Response, string? FailureMessage)
    {
        public static readonly ProviderOutcome NoProvider = new(null, null);
    }
}