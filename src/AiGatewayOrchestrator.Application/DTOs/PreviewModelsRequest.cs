namespace AiGatewayOrchestrator.Application.DTOs;

/// <summary>
/// Lists models with credentials that are not saved. With <see cref="GatewayId"/> that gateway's
/// stored credentials are the base and the non-blank <see cref="Credentials"/> override them per key.
/// </summary>
public sealed class PreviewModelsRequest
{
    public Dictionary<string, string>? Credentials { get; set; }
    public Guid? GatewayId { get; set; }
}
