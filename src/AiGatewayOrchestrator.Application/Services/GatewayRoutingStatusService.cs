using System.Net;
using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;

namespace AiGatewayOrchestrator.Application.Services;

/// <summary>
/// Probes a configured gateway by listing its models with the configuration's own
/// credentials. Status values (reachable / unreachable / unknown / disabled) are a frontend
/// contract; <see cref="GatewayRoutingStatusResponse.Detail"/> explains failures without secrets.
/// An inactive gateway is reported as disabled and a gateway the circuit breaker marked down as
/// down, both without any outbound call.
/// </summary>
public sealed class GatewayRoutingStatusService(
    IGatewayConfigurationRepository repository,
    IEnumerable<IGatewayProvider> providers,
    IProviderTypePolicy providerTypePolicy,
    IGatewayHealthTracker healthTracker) : IGatewayRoutingStatusService
{
    private const string Reachable = "reachable";
    private const string Unreachable = "unreachable";
    private const string Unknown = "unknown";
    private const string Disabled = "disabled";
    private const string Down = "down";

    public async Task<GatewayRoutingStatusResponse> GetStatusAsync(Guid gatewayId, CancellationToken cancellationToken = default)
    {
        var configuration = await FetchConfigurationOrThrowAsync(gatewayId, cancellationToken);
        var activity = providerTypePolicy.ActivityOf(configuration);

        if (activity != GatewayActivity.Active)
            return Respond(configuration, Disabled, checkedAt: null, DescribeInactivity(activity, configuration.ProviderType));

        var board = await healthTracker.GetBoardAsync(cancellationToken);
        if (board.IsDown(configuration.Id))
            return Respond(configuration, Down, checkedAt: null, board.DescribeDown(configuration.Id, healthTracker.MaxTrips));

        var provider = ResolveProvider(configuration.ProviderType);

        if (provider is null)
            return Respond(configuration, Unknown, checkedAt: null, $"no provider for type '{configuration.ProviderType}'");

        return await ProbeAsync(provider, configuration, cancellationToken);
    }

    private async Task<GatewayConfiguration> FetchConfigurationOrThrowAsync(Guid gatewayId, CancellationToken cancellationToken)
    {
        var configuration = await repository.GetByIdAsync(gatewayId, cancellationToken);
        return configuration ?? throw new GatewayNotFoundException(gatewayId);
    }

    private static async Task<GatewayRoutingStatusResponse> ProbeAsync(
        IGatewayProvider provider,
        GatewayConfiguration configuration,
        CancellationToken cancellationToken)
    {
        try
        {
            await provider.ListModelsAsync(configuration.Credentials, cancellationToken);
            return Respond(configuration, Reachable, DateTimeOffset.UtcNow, detail: null);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            return Respond(configuration, Unreachable, DateTimeOffset.UtcNow, DescribeFailure(ex));
        }
    }

    private static string DescribeInactivity(GatewayActivity activity, string providerType) => activity switch
    {
        GatewayActivity.ProviderTypeDisabled => $"provider type {providerType} is disabled in the server configuration",
        _ => "turned off for this gateway",
    };

    // Provider exception messages are credential-free by contract; anything else is
    // reported generically because its message may carry hosts, URLs or secrets.
    private static string DescribeFailure(Exception exception) => exception switch
    {
        GatewayProviderException { IsTimeout: true } => "timed out",
        GatewayProviderException { StatusCode: { } status } => DescribeStatus(status),
        GatewayProviderException provider => provider.Message,
        OperationCanceledException => "timed out",
        _ => "probe failed",
    };

    private static string DescribeStatus(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => $"HTTP {(int)status}: credentials rejected",
        HttpStatusCode.TooManyRequests => $"HTTP {(int)status}: rate limited",
        HttpStatusCode.NotFound => $"HTTP {(int)status}: models endpoint not found",
        _ => $"HTTP {(int)status}: gateway error",
    };

    private static GatewayRoutingStatusResponse Respond(
        GatewayConfiguration configuration,
        string status,
        DateTimeOffset? checkedAt,
        string? detail) =>
        new()
        {
            GatewayId = configuration.Id,
            ProviderType = configuration.ProviderType,
            Status = status,
            CheckedAt = checkedAt,
            Detail = detail,
        };

    private IGatewayProvider? ResolveProvider(string providerType) =>
        providers.FirstOrDefault(p => p.CanHandle(providerType));
}
