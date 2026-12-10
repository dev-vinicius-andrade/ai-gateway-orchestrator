namespace AiGatewayOrchestrator.Application.Models;

/// <summary>
/// The result of one <see cref="CompatibilityCheck"/>. <see cref="HttpStatus"/> is null when no
/// response arrived (network error, timeout, missing credential, skipped);
/// <see cref="Detail"/> is short, human readable and never contains a credential value.
/// </summary>
public sealed record CompatibilityCheckResult(
    CompatibilityCheck Check,
    CompatibilityOutcome Outcome,
    int? HttpStatus,
    long DurationMs,
    string? Detail)
{
    public static CompatibilityCheckResult Passed(CompatibilityCheck check, int httpStatus, string? detail = null) =>
        new(check, CompatibilityOutcome.Passed, httpStatus, DurationMs: 0, detail);

    public static CompatibilityCheckResult Failed(CompatibilityCheck check, int? httpStatus, string detail) =>
        new(check, CompatibilityOutcome.Failed, httpStatus, DurationMs: 0, detail);

    public static CompatibilityCheckResult Skipped(CompatibilityCheck check, string detail) =>
        new(check, CompatibilityOutcome.Skipped, HttpStatus: null, DurationMs: 0, detail);

    public bool IsPassed => Outcome == CompatibilityOutcome.Passed;

    /// <summary>
    /// True when Anthropic refused a subscription token because the request did not come from
    /// Claude Code (HTTP 429 <c>rate_limit_error</c> without any subscription rate-limit header).
    /// Claude Code's own requests through the relay are not affected.
    /// </summary>
    public bool RefusedOutsideClaudeCode { get; init; }
}
