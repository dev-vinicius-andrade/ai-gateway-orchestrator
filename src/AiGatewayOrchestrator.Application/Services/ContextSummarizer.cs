using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.Services;

public sealed class ContextSummarizer : IContextSummarizer
{
    private const int MaxRecentMessages = 3;

    public Task<IReadOnlyList<ChatMessage>> SummarizeAsync(
        IReadOnlyList<ChatMessage> messages,
        string failedProviderType,
        CancellationToken cancellationToken = default)
    {
        var summary = BuildSummary(messages, failedProviderType);
        return Task.FromResult<IReadOnlyList<ChatMessage>>(summary);
    }

    private static IReadOnlyList<ChatMessage> BuildSummary(
        IReadOnlyList<ChatMessage> messages,
        string failedProviderType)
    {
        var recentMessages = ExtractRecentMessages(messages);
        var systemMessage = CreateFailureNotice(failedProviderType);

        return [systemMessage, .. recentMessages];
    }

    private static IReadOnlyList<ChatMessage> ExtractRecentMessages(IReadOnlyList<ChatMessage> messages)
    {
        if (messages.Count <= MaxRecentMessages)
            return messages;

        return messages.Skip(messages.Count - MaxRecentMessages).ToList();
    }

    private static ChatMessage CreateFailureNotice(string failedProviderType) =>
        new("system", $"Previous gateway ({failedProviderType}) failed. Continuing with summary of recent context:");
}