using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using Microsoft.Extensions.Logging;

namespace AiGatewayOrchestrator.Application.Services;

public sealed class ContextSummarizer(
    ITextSummarizationClient summarizationClient,
    ILogger<ContextSummarizer> logger) : IContextSummarizer
{
    private const int MaxRecentMessages = 3;

    public async Task<IReadOnlyList<ChatMessage>> SummarizeAsync(
        IReadOnlyList<ChatMessage> messages,
        string failedProviderType,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await SummarizeWithAiAsync(messages, failedProviderType, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "AI summarization failed for provider {FailedProviderType}; falling back to heuristic summary",
                failedProviderType);
            return BuildHeuristicSummary(messages, failedProviderType);
        }
    }

    // Failover must never fail because summarization failed: every client error is
    // caught above and degrades to the heuristic. Cancellation alone rethrows so the
    // caller's own cancellation still propagates.
    private async Task<IReadOnlyList<ChatMessage>> SummarizeWithAiAsync(
        IReadOnlyList<ChatMessage> messages,
        string failedProviderType,
        CancellationToken cancellationToken)
    {
        var transcript = BuildTranscript(messages);
        var summary = await summarizationClient.SummarizeAsync(transcript, failedProviderType, cancellationToken);

        return [CreateFailureNotice(failedProviderType), new ChatMessage("user", summary)];
    }

    private static IReadOnlyList<ChatMessage> BuildHeuristicSummary(
        IReadOnlyList<ChatMessage> messages,
        string failedProviderType)
    {
        var recentMessages = ExtractRecentMessages(messages);
        return [CreateFailureNotice(failedProviderType), .. recentMessages];
    }

    private static string BuildTranscript(IReadOnlyList<ChatMessage> messages) =>
        string.Join(Environment.NewLine, messages.Select(m => $"{m.Role}: {m.Content}"));

    private static IReadOnlyList<ChatMessage> ExtractRecentMessages(IReadOnlyList<ChatMessage> messages)
    {
        if (messages.Count <= MaxRecentMessages)
            return messages;

        return messages.Skip(messages.Count - MaxRecentMessages).ToList();
    }

    private static ChatMessage CreateFailureNotice(string failedProviderType) =>
        new("system", $"Previous gateway ({failedProviderType}) failed. Continuing with summary of recent context:");
}