namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class ClaudeCodeCompatibilityResponse
{
    /// <summary>ready | convertible | unsupported.</summary>
    public string Verdict { get; set; } = "";
    /// <summary>One or two plain sentences for the user.</summary>
    public string Message { get; set; } = "";
}
