using AiGatewayOrchestrator.Application.DTOs;

namespace AiGatewayOrchestrator.Application.Models;

/// <summary>Outcome of first-run setup: the new admin's session and the first API key (shown once).</summary>
public sealed record SetupResult(AdminSession Session, CreatedApiKeyResponse ApiKey);
