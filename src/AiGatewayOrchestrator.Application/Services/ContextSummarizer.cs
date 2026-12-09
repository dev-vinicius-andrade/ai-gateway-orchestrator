using AiGatewayOrchestrator.Application.Exceptions;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using Microsoft.Extensions.Logging;

namespace AiGatewayOrchestrator.Application.Services;

/// <summary>
/// Builds the conversation handed to the next gateway after a failure. Both shapes keep the
/// caller's own system messages first and end with the latest user message:
/// AI summary: [caller system messages..., failure notice, system: summary, last user message].
/// Heuristic:  [caller system messages..., failure notice, last three non-system messages].
/// The summary travels as a system message (introduced by the notice right before it) so no
/// provider sees two consecutive user turns.
/// </summary>
public sealed class ContextSummarizer(
    ITextSummarizationClient summarizationClient,
    ILogger<ContextSummarizer> logger) : IContextSummarizer
{
    private const int MaxRecentMessages = 3;
    private const string SystemRole = "system";
    private const string UserRole = "user";

    // Failover must never fail because summarization failed: every client error degrades to
    // the heuristic. Only the caller's own cancellation propagates; a cancellation the
    // client raised on its own (e.g. an HttpClient timeout) is just another failure.
    public async Task<IReadOnlyList<ChatMessage>> SummarizeAsync(
        IReadOnlyList<ChatMessage> messages,
        string failedProviderType,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await SummarizeWithAiAsync(messages, failedProviderType, cancellationToken);
        }
        catch (SummarizationNotConfiguredException)
        {
            logger.LogDebug(
                "AI summarization is not configured; using the heuristic summary after provider {FailedProviderType} failed",
                failedProviderType);
            return BuildHeuristicSummary(messages, failedProviderType);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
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

    private async Task<IReadOnlyList<ChatMessage>> SummarizeWithAiAsync(
        IReadOnlyList<ChatMessage> messages,
        string failedProviderType,
        CancellationToken cancellationToken)
    {
        var transcript = BuildTranscript(messages);
        var summary = await summarizationClient.SummarizeAsync(transcript, failedProviderType, cancellationToken);

        return
        [
            .. ExtractSystemMessages(messages),
            CreateFailureNotice(failedProviderType),
            new ChatMessage(SystemRole, summary),
            .. ExtractLastUserMessage(messages),
        ];
    }

    private static IReadOnlyList<ChatMessage> BuildHeuristicSummary(
        IReadOnlyList<ChatMessage> messages,
        string failedProviderType) =>
        [
            .. ExtractSystemMessages(messages),
            CreateFailureNotice(failedProviderType),
            .. ExtractRecentMessages(messages),
        ];

    private static string BuildTranscript(IReadOnlyList<ChatMessage> messages) =>
        string.Join(Environment.NewLine, messages.Select(m => $"{m.Role}: {m.Content}"));

    private static IEnumerable<ChatMessage> ExtractSystemMessages(IReadOnlyList<ChatMessage> messages) =>
        messages.Where(IsSystem);

    private static IEnumerable<ChatMessage> ExtractLastUserMessage(IReadOnlyList<ChatMessage> messages) =>
        messages.Where(m => string.Equals(m.Role, UserRole, StringComparison.OrdinalIgnoreCase)).TakeLast(1);

    private static IEnumerable<ChatMessage> ExtractRecentMessages(IReadOnlyList<ChatMessage> messages) =>
        messages.Where(m => !IsSystem(m)).TakeLast(MaxRecentMessages);

    private static bool IsSystem(ChatMessage message) =>
        string.Equals(message.Role, SystemRole, StringComparison.OrdinalIgnoreCase);

    private static ChatMessage CreateFailureNotice(string failedProviderType) =>
        new(SystemRole, $"Previous gateway ({failedProviderType}) failed. Continuing with summary of recent context:");
}
