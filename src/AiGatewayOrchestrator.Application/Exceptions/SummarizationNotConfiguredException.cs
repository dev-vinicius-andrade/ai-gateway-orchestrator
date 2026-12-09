namespace AiGatewayOrchestrator.Application.Exceptions;

/// <summary>
/// Thrown by an <see cref="Interfaces.ITextSummarizationClient"/> that has no summarization
/// endpoint configured, before any request is made. The ContextSummarizer treats it as an
/// expected state (heuristic fallback, Debug log) rather than a failure.
/// </summary>
public sealed class SummarizationNotConfiguredException(string message) : InvalidOperationException(message);
