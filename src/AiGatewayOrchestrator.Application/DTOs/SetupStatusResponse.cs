namespace AiGatewayOrchestrator.Application.DTOs;

/// <summary>Body of <c>GET /api/setup/status</c>.</summary>
public sealed class SetupStatusResponse
{
    /// <summary>True until first-run setup has created the admin.</summary>
    public bool SetupRequired { get; set; }

    /// <summary>True while the legacy <c>Auth:ApiKey</c> (GATEWAY_API_KEY) is configured and still accepted.</summary>
    public bool LegacyApiKeyConfigured { get; set; }
}
