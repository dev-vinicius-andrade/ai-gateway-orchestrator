namespace AiGatewayOrchestrator.Application.Models;

/// <summary>
/// One of the protocol checks run against a gateway by
/// <c>POST /api/gateway-configurations/{id}/compatibility</c>, in the order they run.
/// </summary>
public enum CompatibilityCheck
{
    /// <summary><c>POST {baseUrl}/v1/chat/completions</c> (OpenAI-compatible, Bearer key).</summary>
    OpenAiChat,

    /// <summary><c>POST {base}/v1/messages</c>, not streamed.</summary>
    AnthropicMessages,

    /// <summary><c>POST {base}/v1/messages</c> with <c>"stream": true</c>: what Claude Code uses.</summary>
    AnthropicStream,
}
