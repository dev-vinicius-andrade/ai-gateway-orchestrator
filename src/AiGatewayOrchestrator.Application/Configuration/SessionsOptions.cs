namespace AiGatewayOrchestrator.Application.Configuration;

/// <summary>Configuration section <c>Sessions</c>: the per-session timeline of relayed calls.</summary>
public sealed class SessionsOptions
{
    public const string SectionName = "Sessions";

    /// <summary>
    /// Store a preview (at most 200 characters) of the last user text of each request on its
    /// <c>request-started</c> event. Stored in the database only, never logged. Default true.
    /// </summary>
    public bool StorePromptPreview { get; set; } = true;

    /// <summary>Events older than this many days are deleted (checked hourly). Default 30.</summary>
    public int RetentionDays { get; set; } = 30;

    public TimeSpan Retention => TimeSpan.FromDays(RetentionDays);

    public bool IsValid() => RetentionDays >= 1;
}
