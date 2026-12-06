namespace AiGatewayOrchestrator.Domain.Records;

public sealed record GatewayResponse(string Content, string ModelUsed, int TokensUsed);