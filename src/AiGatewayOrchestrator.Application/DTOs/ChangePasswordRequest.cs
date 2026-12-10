namespace AiGatewayOrchestrator.Application.DTOs;

/// <summary>Body of <c>PUT /api/auth/password</c>.</summary>
public sealed class ChangePasswordRequest
{
    public string? CurrentPassword { get; set; }
    public string? NewPassword { get; set; }
}
