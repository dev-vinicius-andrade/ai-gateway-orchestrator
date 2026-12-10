namespace AiGatewayOrchestrator.Application.Models;

/// <summary>The managed API key a request authenticated with.</summary>
public sealed record ApiKeyIdentity(Guid Id, string Name);
