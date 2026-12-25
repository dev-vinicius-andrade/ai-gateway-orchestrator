using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class GatewayConfigurationResponse
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string ProviderType { get; set; } = "";
    public int Priority { get; set; }
    public string ModelId { get; set; } = "";

    /// <summary>Models tried in order on this gateway after <see cref="ModelId"/> failed with a model-specific error.</summary>
    public IReadOnlyList<string> FallbackModelIds { get; set; } = [];

    /// <summary>Ordered rules replacing a client-requested model on the Messages relay (first match wins).</summary>
    public IReadOnlyList<ModelMappingResponse> ModelMappings { get; set; } = [];
    public string EffortLevel { get; set; } = "";
    public bool UltraMode { get; set; }

    /// <summary>The per-gateway switch.</summary>
    public bool Enabled { get; set; }

    /// <summary>False when the server configuration (<c>Gateways:EnabledProviderTypes</c>) disables this
    /// gateway's provider type. The gateway is active only when both flags are true.</summary>
    public bool ProviderTypeEnabled { get; set; }

    /// <summary>Names of the stored credentials (never their values): the provider type's declared
    /// keys first in schema order, then any other key alphabetically.</summary>
    public IReadOnlyList<string> CredentialKeys { get; set; } = [];

    /// <summary>The stored <c>baseUrl</c> credential (an address, not a secret); null when none is stored.</summary>
    public string? BaseUrl { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>The gateway's circuit-breaker state (up, down or trial).</summary>
    public GatewayHealthResponse Health { get; set; } = new();

    /// <summary>
    /// Maps a configuration; <paramref name="providerTypeEnabled"/> comes from the server configuration,
    /// <paramref name="credentialSchema"/> from the provider handling its type and <paramref name="health"/>
    /// from the health tracker, not from the entity.
    /// </summary>
    public static GatewayConfigurationResponse From(
        GatewayConfiguration entity,
        bool providerTypeEnabled,
        CredentialSchema credentialSchema,
        GatewayHealthResponse? health = null) =>
        new()
        {
            Id = entity.Id,
            Name = entity.Name,
            ProviderType = entity.ProviderType,
            Priority = entity.Priority.Value,
            ModelId = entity.ModelId,
            FallbackModelIds = [.. entity.FallbackModelIds],
            ModelMappings = [.. entity.ModelMappings.Select(mapping => (ModelMappingResponse)mapping)],
            EffortLevel = entity.EffortLevel.Value,
            UltraMode = entity.UltraMode,
            Enabled = entity.Enabled,
            ProviderTypeEnabled = providerTypeEnabled,
            CredentialKeys = credentialSchema.OrderKeys(entity.Credentials.Keys),
            BaseUrl = StoredBaseUrl(entity),
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt,
            Health = health ?? new GatewayHealthResponse(),
        };

    private static string? StoredBaseUrl(GatewayConfiguration entity) =>
        entity.Credentials.TryGetValue(ApiKeyProviderType.BaseUrlCredential, out var baseUrl) && !string.IsNullOrWhiteSpace(baseUrl)
            ? baseUrl
            : null;
}
