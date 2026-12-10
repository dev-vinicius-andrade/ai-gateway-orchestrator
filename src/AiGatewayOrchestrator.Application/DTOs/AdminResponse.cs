using AiGatewayOrchestrator.Application.Models;

namespace AiGatewayOrchestrator.Application.DTOs;

/// <summary>The signed-in admin (<c>POST /api/auth/login</c>, <c>GET /api/auth/me</c>).</summary>
public sealed class AdminResponse
{
    public string Username { get; set; } = "";

    public static implicit operator AdminResponse(AdminSession session) =>
        new() { Username = session.Username };
}
