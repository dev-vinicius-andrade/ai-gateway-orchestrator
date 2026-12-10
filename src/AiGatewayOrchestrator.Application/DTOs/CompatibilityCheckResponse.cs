using AiGatewayOrchestrator.Application.Models;

namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class CompatibilityCheckResponse
{
    /// <summary>openai-chat | anthropic-messages | anthropic-stream.</summary>
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    /// <summary>passed | failed | skipped.</summary>
    public string Outcome { get; set; } = "";
    /// <summary>Null when no response arrived (network error, timeout, missing credential, skipped).</summary>
    public int? HttpStatus { get; set; }
    /// <summary>0 when skipped.</summary>
    public long DurationMs { get; set; }
    /// <summary>Short, secret-free explanation; null (or a short note) when passed.</summary>
    public string? Detail { get; set; }

    public static implicit operator CompatibilityCheckResponse(CompatibilityCheckResult result) =>
        new()
        {
            Id = IdOf(result.Check),
            Label = LabelOf(result.Check),
            Outcome = OutcomeOf(result.Outcome),
            HttpStatus = result.HttpStatus,
            DurationMs = result.DurationMs,
            Detail = result.Detail,
        };

    private static string IdOf(CompatibilityCheck check) => check switch
    {
        CompatibilityCheck.OpenAiChat => "openai-chat",
        CompatibilityCheck.AnthropicMessages => "anthropic-messages",
        CompatibilityCheck.AnthropicStream => "anthropic-stream",
        _ => throw new ArgumentOutOfRangeException(nameof(check), check, "Unknown compatibility check."),
    };

    private static string LabelOf(CompatibilityCheck check) => check switch
    {
        CompatibilityCheck.OpenAiChat => "OpenAI chat completions",
        CompatibilityCheck.AnthropicMessages => "Anthropic messages",
        CompatibilityCheck.AnthropicStream => "Anthropic streaming (used by Claude Code)",
        _ => throw new ArgumentOutOfRangeException(nameof(check), check, "Unknown compatibility check."),
    };

    private static string OutcomeOf(CompatibilityOutcome outcome) => outcome switch
    {
        CompatibilityOutcome.Passed => "passed",
        CompatibilityOutcome.Failed => "failed",
        CompatibilityOutcome.Skipped => "skipped",
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown compatibility outcome."),
    };
}
