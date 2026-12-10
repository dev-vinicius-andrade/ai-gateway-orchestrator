namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class GatewayCompatibilityResponse
{
    public Guid GatewayId { get; set; }
    public string GatewayName { get; set; } = "";
    public string ProviderType { get; set; } = "";
    /// <summary>The base URL the checks used (not a secret); null when it could not be resolved.</summary>
    public string? BaseUrl { get; set; }
    public string ModelId { get; set; } = "";
    public DateTimeOffset CheckedAt { get; set; }
    /// <summary>Always openai-chat, anthropic-messages, anthropic-stream, in that order.</summary>
    public IReadOnlyList<CompatibilityCheckResponse> Checks { get; set; } = [];
    public ClaudeCodeCompatibilityResponse ClaudeCode { get; set; } = new();
}
