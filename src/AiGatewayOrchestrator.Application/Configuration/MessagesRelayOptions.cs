namespace AiGatewayOrchestrator.Application.Configuration;

/// <summary>
/// Configuration section <c>MessagesRelay</c>. The upstream HTTP client has no timeout of its
/// own (a streamed reply may legitimately run for many minutes), so these two limits are what
/// detect a gateway that stalls.
/// </summary>
public sealed class MessagesRelayOptions
{
    public const string SectionName = "MessagesRelay";

    /// <summary>Seconds a gateway may take to send response headers plus the first event of a stream. Default 60.</summary>
    public int FirstEventTimeoutSeconds { get; set; } = 60;

    /// <summary>Longest gap, in seconds, between two events of a stream (<c>ping</c> counts). Default 120.</summary>
    public int StreamIdleTimeoutSeconds { get; set; } = 120;

    /// <summary>
    /// Seconds a non-streamed call (<c>stream: false</c>, <c>count_tokens</c>) may take for the
    /// whole reply. Separate from the first-event timeout because a non-streamed reply only
    /// arrives once the full generation is done. Default 600.
    /// </summary>
    public int CompleteReplyTimeoutSeconds { get; set; } = 600;

    public TimeSpan FirstEventTimeout => TimeSpan.FromSeconds(FirstEventTimeoutSeconds);

    public TimeSpan StreamIdleTimeout => TimeSpan.FromSeconds(StreamIdleTimeoutSeconds);

    public TimeSpan CompleteReplyTimeout => TimeSpan.FromSeconds(CompleteReplyTimeoutSeconds);

    public bool IsValid() =>
        FirstEventTimeoutSeconds >= 1 && StreamIdleTimeoutSeconds >= 1 && CompleteReplyTimeoutSeconds >= 1;
}
