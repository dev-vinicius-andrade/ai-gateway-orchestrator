using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Domain.Records;

/// <summary>
/// One step of a relayed call on a client session's timeline (request started, a gateway failed,
/// a switch, a takeover, a retry wait, the outcome, or a gateway health change the call caused).
/// Holds no credentials; <see cref="PromptPreview"/> is the only piece of conversation content and
/// is never logged.
/// </summary>
public sealed record RelayEvent(
    Guid Id,
    string SessionKey,
    Guid RequestId,
    DateTimeOffset OccurredAt,
    string Kind,
    Guid? GatewayId,
    string? GatewayName,
    string? Detail,
    string? Model,
    int? InputTokens,
    int? OutputTokens,
    string? PromptPreview)
{
    public const int MaxSessionKeyLength = 128;
    public const int MaxKindLength = 32;
    public const int MaxDetailLength = 500;
    public const int MaxModelLength = GatewayConfiguration.MaxModelIdLength;
    public const int MaxPromptPreviewLength = 200;

    /// <summary>A new event with a time-ordered id; text fields are cut to their column lengths.</summary>
    public static RelayEvent Create(
        string sessionKey,
        Guid requestId,
        DateTimeOffset occurredAt,
        string kind,
        Guid? gatewayId = null,
        string? gatewayName = null,
        string? detail = null,
        string? model = null,
        int? inputTokens = null,
        int? outputTokens = null,
        string? promptPreview = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);

        var utc = occurredAt.ToUniversalTime();
        return new RelayEvent(
            Guid.CreateVersion7(utc),
            Cut(sessionKey, MaxSessionKeyLength)!,
            requestId,
            utc,
            Cut(kind, MaxKindLength)!,
            gatewayId,
            Cut(gatewayName, GatewayConfiguration.MaxNameLength),
            Cut(detail, MaxDetailLength),
            Cut(model, MaxModelLength),
            inputTokens,
            outputTokens,
            Cut(promptPreview, MaxPromptPreviewLength));
    }

    private static string? Cut(string? text, int maxLength) =>
        text is null || text.Length <= maxLength ? text : text[..maxLength];
}
