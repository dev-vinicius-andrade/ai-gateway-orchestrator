namespace AiGatewayOrchestrator.Application.DTOs;

/// <summary>Body of <c>POST /api/auth/login</c>.</summary>
public sealed class LoginRequest
{
    public string? Username { get; set; }
    public string? Password { get; set; }
}
