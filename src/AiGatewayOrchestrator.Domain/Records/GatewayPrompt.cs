using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Domain.Records;

public sealed record GatewayPrompt(
    string Content,
    IReadOnlyList<ChatMessage> Messages,
    string ModelId,
    EffortLevel EffortLevel,
    bool UltraMode,
    IReadOnlyDictionary<string, string>? Credentials = null);