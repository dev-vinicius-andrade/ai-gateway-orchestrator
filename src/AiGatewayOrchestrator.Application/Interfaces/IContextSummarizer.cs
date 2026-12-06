using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.Interfaces;

public interface IContextSummarizer
{
    Task<IReadOnlyList<ChatMessage>> SummarizeAsync(
        IReadOnlyList<ChatMessage> messages,
        string failedProviderType,
        CancellationToken cancellationToken = default);
}