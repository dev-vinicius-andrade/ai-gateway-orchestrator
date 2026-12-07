using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;

namespace AiGatewayOrchestrator.Application.Services;

public sealed class GatewayRoutingStatusService(
    IGatewayConfigurationRepository repository,
    IEnumerable<IGatewayProvider> providers) : IGatewayRoutingStatusService
{
    public async Task<GatewayRoutingStatusResponse> GetStatusAsync(Guid gatewayId, CancellationToken cancellationToken = default)
    {
        var configuration = await FetchConfigurationOrThrowAsync(gatewayId, cancellationToken);
        return await ProbeProviderAsync(configuration, cancellationToken);
    }

    private async Task<GatewayConfiguration> FetchConfigurationOrThrowAsync(Guid gatewayId, CancellationToken cancellationToken)
    {
        var configuration = await repository.GetByIdAsync(gatewayId, cancellationToken);
        return configuration ?? throw new GatewayNotFoundException(gatewayId);
    }

    private async Task<GatewayRoutingStatusResponse> ProbeProviderAsync(
        GatewayConfiguration configuration,
        CancellationToken cancellationToken)
    {
        var provider = ResolveProvider(configuration.ProviderType);

        if (provider is null)
            return new GatewayRoutingStatusResponse
            {
                GatewayId = configuration.Id,
                ProviderType = configuration.ProviderType,
                Status = "unknown",
                CheckedAt = null,
            };

        try
        {
            await provider.ListModelsAsync(cancellationToken);
            return Reachable(configuration);
        }
        catch (Exception)
        {
            return new GatewayRoutingStatusResponse
            {
                GatewayId = configuration.Id,
                ProviderType = configuration.ProviderType,
                Status = "unreachable",
                CheckedAt = DateTimeOffset.UtcNow,
            };
        }
    }

    private static GatewayRoutingStatusResponse Reachable(GatewayConfiguration configuration) =>
        new()
        {
            GatewayId = configuration.Id,
            ProviderType = configuration.ProviderType,
            Status = "reachable",
            CheckedAt = DateTimeOffset.UtcNow,
        };

    private IGatewayProvider? ResolveProvider(string providerType) =>
        providers.FirstOrDefault(p => p.CanHandle(providerType));
}
