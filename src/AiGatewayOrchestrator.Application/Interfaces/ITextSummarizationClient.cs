namespace AiGatewayOrchestrator.Application.Interfaces;

public interface ITextSummarizationClient
{
    Task<string> SummarizeAsync(string conversationTranscript, string failedProviderType, CancellationToken cancellationToken = default);
}