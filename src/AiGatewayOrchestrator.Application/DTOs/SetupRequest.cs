namespace AiGatewayOrchestrator.Application.DTOs;

/// <summary>Body of <c>POST /api/setup</c>. Fields are optional on the wire so the domain rules produce the 400 messages.</summary>
public sealed class SetupRequest
{
    public string? SetupCode { get; set; }
    public string? Username { get; set; }
    public string? Password { get; set; }
}
