using AiGatewayOrchestrator.Application.Models;

namespace AiGatewayOrchestrator.Application.DTOs;

/// <summary>Body of a successful <c>POST /api/setup</c>: the admin's username and the first API key, shown once.</summary>
public sealed class SetupResponse
{
    public string Username { get; set; } = "";
    public CreatedApiKeyResponse ApiKey { get; set; } = new();

    public static implicit operator SetupResponse(SetupResult result) =>
        new() { Username = result.Session.Username, ApiKey = result.ApiKey };
}
