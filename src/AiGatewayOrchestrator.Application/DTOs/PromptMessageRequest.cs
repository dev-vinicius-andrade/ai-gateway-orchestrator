namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class PromptMessageRequest
{
    /// <summary>system | user | assistant (case-sensitive).</summary>
    public string? Role { get; set; }
    public string? Content { get; set; }
}
