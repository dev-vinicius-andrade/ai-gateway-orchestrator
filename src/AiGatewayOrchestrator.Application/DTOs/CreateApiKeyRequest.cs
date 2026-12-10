namespace AiGatewayOrchestrator.Application.DTOs;

/// <summary>Body of <c>POST /api/api-keys</c>.</summary>
public sealed class CreateApiKeyRequest
{
    public string? Name { get; set; }
}
