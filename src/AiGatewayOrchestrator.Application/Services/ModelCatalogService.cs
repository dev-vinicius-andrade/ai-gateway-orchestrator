using System.Globalization;
using AiGatewayOrchestrator.Application.Configuration;
using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Application.Services;

public sealed class ModelCatalogService(
    IGatewayConfigurationRepository repository,
    IEnumerable<IGatewayProvider> providers,
    IModelCatalogCache cache,
    TimeProvider timeProvider,
    IOptions<ModelCatalogOptions> options,
    ILogger<ModelCatalogService> logger) : IModelCatalogService
{
    public async Task<ModelCatalogResponse> GetCatalogAsync(bool refresh, CancellationToken cancellationToken = default)
    {
        if (!refresh && cache.TryGet() is { } cached)
            return cached;

        var generation = cache.Generation;
        var catalog = await BuildCatalogAsync(cancellationToken);
        cache.Store(catalog, generation);
        return catalog;
    }

    private async Task<ModelCatalogResponse> BuildCatalogAsync(CancellationToken cancellationToken)
    {
        var fetchedAt = timeProvider.GetUtcNow();
        var configurations = await repository.GetAllOrderedByPriorityAsync(cancellationToken);
        var gatewayGroups = configurations
            .Where(configuration => !AnthropicProviderTypes.IsSubscription(configuration.ProviderType))
            .Select(configuration => GatewayGroupAsync(configuration, cancellationToken));
        var groups = await Task.WhenAll(gatewayGroups.Append(BuiltInGroupAsync(cancellationToken)));
        return new ModelCatalogResponse { Groups = groups, FetchedAt = fetchedAt };
    }

    private async Task<ModelCatalogGroupResponse> GatewayGroupAsync(GatewayConfiguration configuration, CancellationToken cancellationToken)
    {
        var listing = await ListWithinDeadlineAsync(configuration.ProviderType, configuration.Credentials, cancellationToken);
        LogWhenFailed(listing, configuration.Id, configuration.ProviderType);
        return ModelCatalogGroupResponse.ForGateway(configuration, listing);
    }

    // The subscription provider answers with its fixed list when no credentials are given.
    private async Task<ModelCatalogGroupResponse> BuiltInGroupAsync(CancellationToken cancellationToken)
    {
        var listing = await ListWithinDeadlineAsync(AnthropicProviderTypes.Subscription, credentials: null, cancellationToken);
        LogWhenFailed(listing, gatewayId: null, AnthropicProviderTypes.Subscription);
        return ModelCatalogGroupResponse.BuiltIn(listing);
    }

    // The provider gets a token that fires at the deadline, and WaitAsync stops waiting at the
    // same time even when a provider ignores its token. Only the caller's own cancellation escapes.
    private async Task<ModelListing> ListWithinDeadlineAsync(
        string providerType,
        IReadOnlyDictionary<string, string>? credentials,
        CancellationToken cancellationToken)
    {
        var timeout = options.Value.GatewayTimeout;
        using var deadline = new CancellationTokenSource(timeout, timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        try
        {
            var models = await ResolveProviderOrThrow(providerType)
                .ListModelsAsync(credentials, linked.Token)
                .WaitAsync(timeout, timeProvider, cancellationToken);
            return ModelListing.Listed(models);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            return ModelListing.Failed(DescribeFailure(exception, timeout));
        }
    }

    private IGatewayProvider ResolveProviderOrThrow(string providerType) =>
        providers.FirstOrDefault(provider => provider.CanHandle(providerType))
            ?? throw new NoGatewayProviderFoundException(providerType);

    // Domain exception messages are credential-free by contract (the same text the per-gateway
    // models endpoint returns as its 502 detail); anything else only keeps its type name.
    private static string DescribeFailure(Exception exception, TimeSpan timeout) => exception switch
    {
        TimeoutException or OperationCanceledException => $"timed out after {FormatSeconds(timeout)} s",
        DomainException domain => domain.Message,
        _ => $"unexpected error ({exception.GetType().Name})",
    };

    private static string FormatSeconds(TimeSpan timeout) =>
        timeout.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);

    private void LogWhenFailed(ModelListing listing, Guid? gatewayId, string providerType)
    {
        if (listing.Error is null)
            return;

        logger.LogWarning(
            "Listing models for the catalog failed for gateway {GatewayId} ({ProviderType}): {Error}",
            gatewayId,
            providerType,
            listing.Error);
    }
}
