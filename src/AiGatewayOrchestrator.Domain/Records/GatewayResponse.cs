namespace AiGatewayOrchestrator.Domain.Records;

public sealed record GatewayResponse(string Content, string ModelUsed, int TokensUsed)
{
    /// <summary>Every token count the provider reported; only the output tokens when not set.</summary>
    public TokenUsage Usage { get; init; } = TokenUsage.None with { OutputTokens = TokensUsed };
}
