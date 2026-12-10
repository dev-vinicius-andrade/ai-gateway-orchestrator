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

    /// <summary>
    /// Comma-separated waits between two rounds (a round tries every eligible gateway once):
    /// the first value after round 1, the second after round 2, ..., the last one repeats.
    /// Every value must be positive. Empty disables the retry loop (one round only).
    /// Default "00:00:02,00:00:05,00:00:15,00:00:30".
    /// </summary>
    public string? RetryDelays { get; set; } = "00:00:02,00:00:05,00:00:15,00:00:30";

    /// <summary>How long a streamed call keeps retrying, counted from its start. Zero (the default) means no limit.</summary>
    public TimeSpan StreamMaxRetryDuration { get; set; } = TimeSpan.Zero;

    /// <summary>How long a non-streamed call (<c>stream: false</c>, <c>count_tokens</c>) keeps retrying, counted from its start. Zero means no limit. Default 5 minutes.</summary>
    public TimeSpan NonStreamMaxRetryDuration { get; set; } = TimeSpan.FromMinutes(5);

    public TimeSpan FirstEventTimeout => TimeSpan.FromSeconds(FirstEventTimeoutSeconds);

    public TimeSpan StreamIdleTimeout => TimeSpan.FromSeconds(StreamIdleTimeoutSeconds);

    public TimeSpan CompleteReplyTimeout => TimeSpan.FromSeconds(CompleteReplyTimeoutSeconds);

    /// <summary>The parsed <see cref="RetryDelays"/>; empty when the loop is disabled or the setting is invalid.</summary>
    public IReadOnlyList<TimeSpan> ParseRetryDelays() => TimeSpanList.ParsePositive(RetryDelays) ?? [];

    public bool IsValid() =>
        FirstEventTimeoutSeconds >= 1 && StreamIdleTimeoutSeconds >= 1 && CompleteReplyTimeoutSeconds >= 1
        && TimeSpanList.ParsePositive(RetryDelays) is not null
        && StreamMaxRetryDuration >= TimeSpan.Zero
        && NonStreamMaxRetryDuration >= TimeSpan.Zero;
}
