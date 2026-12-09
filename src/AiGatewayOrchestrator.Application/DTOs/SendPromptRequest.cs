using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.DTOs;

/// <summary>
/// Conversation to route. Fields are nullable on purpose: every shape rule (missing or
/// empty list, blank role or content, unknown role, last message not from the user) is
/// enforced by <see cref="GatewayPrompt.FromConversation"/> so all of them surface as the
/// same 400 ProblemDetails.
/// </summary>
public sealed class SendPromptRequest
{
    public List<PromptMessageRequest?>? Messages { get; set; }

    public static explicit operator GatewayPrompt(SendPromptRequest request) =>
        GatewayPrompt.FromConversation(ToChatMessages(request.Messages));

    private static IReadOnlyList<ChatMessage> ToChatMessages(List<PromptMessageRequest?>? messages) =>
        messages?.Select(message => new ChatMessage(message?.Role ?? "", message?.Content ?? "")).ToList() ?? [];
}
