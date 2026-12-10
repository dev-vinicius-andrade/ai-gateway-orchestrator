using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Application.DTOs;

/// <summary>
/// One source of models in the catalog. <see cref="Source"/> is <c>gateway</c> (a saved gateway,
/// listed with its own stored credentials) or <c>built-in</c> (the credential-less Claude list).
/// When listing failed <see cref="Error"/> holds a short credential-free reason and
/// <see cref="Models"/> is empty.
/// </summary>
public sealed class ModelCatalogGroupResponse
{
    public const string GatewaySource = "gateway";
    public const string BuiltInSource = "built-in";

    public string Source { get; init; } = "";
    public Guid? GatewayId { get; init; }
    public string? GatewayName { get; init; }
    public string ProviderType { get; init; } = "";
    public IReadOnlyList<ModelInfoResponse> Models { get; init; } = [];
    public string? Error { get; init; }

    public static ModelCatalogGroupResponse ForGateway(GatewayConfiguration configuration, ModelListing listing) =>
        new()
        {
            Source = GatewaySource,
            GatewayId = configuration.Id,
            GatewayName = configuration.Name,
            ProviderType = configuration.ProviderType,
            Models = listing.Models,
            Error = listing.Error,
        };

    public static ModelCatalogGroupResponse BuiltIn(ModelListing listing) =>
        new()
        {
            Source = BuiltInSource,
            ProviderType = AnthropicProviderTypes.Subscription,
            Models = listing.Models,
            Error = listing.Error,
        };
}
