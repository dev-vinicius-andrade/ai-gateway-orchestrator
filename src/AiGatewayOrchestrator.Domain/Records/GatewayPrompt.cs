using System.Collections.Frozen;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Domain.Records;

public sealed record GatewayPrompt(
    string Content,
    IReadOnlyList<ChatMessage> Messages,
    string ModelId,
    EffortLevel EffortLevel,
    bool UltraMode,
    IReadOnlyDictionary<string, string>? Credentials = null)
{
    private const string UserRole = "user";

    private static readonly FrozenSet<string> AllowedRoles =
        FrozenSet.Create(StringComparer.Ordinal, "system", UserRole, "assistant");

    /// <summary>
    /// Builds a routable prompt from a client conversation. Roles are case-sensitive
    /// (system, user, assistant) and the conversation must end with a user message, whose
    /// content becomes <see cref="Content"/>. ModelId, EffortLevel, UltraMode and Credentials
    /// are neutral placeholders: the routing engine replaces them per gateway configuration.
    /// </summary>
    /// <exception cref="InvalidPromptException">The conversation breaks one of the rules above.</exception>
    public static GatewayPrompt FromConversation(IReadOnlyList<ChatMessage> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);
        EnsureNotEmpty(messages);
        EnsureNoBlankRole(messages);
        EnsureNoBlankContent(messages);
        EnsureOnlyAllowedRoles(messages);
        EnsureEndsWithUserMessage(messages);

        return new GatewayPrompt(messages[^1].Content, [.. messages], string.Empty, EffortLevel.Medium, UltraMode: false);
    }

    private static void EnsureNotEmpty(IReadOnlyList<ChatMessage> messages)
    {
        if (messages.Count == 0)
            throw new InvalidPromptException("At least one message is required.");
    }

    private static void EnsureNoBlankRole(IReadOnlyList<ChatMessage> messages)
    {
        var index = IndexOfFirst(messages, message => string.IsNullOrWhiteSpace(message.Role));
        if (index >= 0)
            throw new InvalidPromptException($"Message at index {index} has a blank role.");
    }

    private static void EnsureNoBlankContent(IReadOnlyList<ChatMessage> messages)
    {
        var index = IndexOfFirst(messages, message => string.IsNullOrWhiteSpace(message.Content));
        if (index >= 0)
            throw new InvalidPromptException($"Message at index {index} has blank content.");
    }

    private static void EnsureOnlyAllowedRoles(IReadOnlyList<ChatMessage> messages)
    {
        var index = IndexOfFirst(messages, message => !AllowedRoles.Contains(message.Role));
        if (index >= 0)
            throw new InvalidPromptException(
                $"Message at index {index} has role '{messages[index].Role}'; allowed roles are system, user and assistant.");
    }

    private static void EnsureEndsWithUserMessage(IReadOnlyList<ChatMessage> messages)
    {
        if (messages[^1].Role != UserRole)
            throw new InvalidPromptException("The last message must have the role 'user'.");
    }

    private static int IndexOfFirst(IReadOnlyList<ChatMessage> messages, Func<ChatMessage, bool> predicate) =>
        messages
            .Select((message, index) => predicate(message) ? index : -1)
            .FirstOrDefault(index => index >= 0, -1);
}
