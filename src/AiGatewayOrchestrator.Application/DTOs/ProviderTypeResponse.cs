using AiGatewayOrchestrator.Application.Models;

namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class ProviderTypeResponse
{
    public string ProviderType { get; set; } = "";

    /// <summary>False when the server configuration (<c>Gateways:EnabledProviderTypes</c>) leaves this type out.</summary>
    public bool Enabled { get; set; }

    /// <summary>The credentials this provider type reads, in display order.</summary>
    public IReadOnlyList<CredentialFieldResponse> Credentials { get; set; } = [];

    public static explicit operator ProviderTypeResponse(ProviderTypeSetting setting) =>
        new()
        {
            ProviderType = setting.ProviderType,
            Enabled = setting.Enabled,
            Credentials = setting.Credentials.Fields.Select(field => (CredentialFieldResponse)field).ToList(),
        };
}
