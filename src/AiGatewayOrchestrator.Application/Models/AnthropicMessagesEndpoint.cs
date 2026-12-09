namespace AiGatewayOrchestrator.Application.Models;

/// <summary>The Anthropic Messages API operation a relayed request targets.</summary>
public enum AnthropicMessagesEndpoint
{
    /// <summary><c>POST /v1/messages</c>.</summary>
    Messages,

    /// <summary><c>POST /v1/messages/count_tokens</c>.</summary>
    CountTokens,
}
