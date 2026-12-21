using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using AiGatewayOrchestrator.Infrastructure.Providers;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Compatibility;

/// <summary>
/// Anthropic accepts a subscription token only on Claude Code's own requests, so a hand-made
/// HTTP request cannot test an <c>anthropic-subscription</c> gateway. When the official Claude
/// Code CLI is installed (<see cref="GatewayCompatibilityOptions.ClaudeCodeCliPath"/>), the
/// streaming check of such a gateway runs <c>claude -p</c> with the stored token
/// (<c>CLAUDE_CODE_OAUTH_TOKEN</c>, the variable <c>claude setup-token</c> is meant for) and
/// the non-streamed check is skipped, because the CLI always streams. Every other gateway, and
/// every gateway when the CLI is missing or disabled, goes to the HTTP probe unchanged.
/// </summary>
internal sealed partial class ClaudeCodeCliCompatibilityProbe(
    HttpGatewayCompatibilityProbe http,
    IClaudeCodeCliRunner cli,
    IOptions<GatewayCompatibilityOptions> options) : IGatewayCompatibilityProbe
{
    public const string Prompt = "Reply with the single word: ok";
    public const string CoveredByCli = "covered by the Claude Code CLI run in the streaming check";

    private GatewayCompatibilityOptions Options => options.Value;

    public string? ResolveBaseUrl(GatewayConfiguration gateway) => http.ResolveBaseUrl(gateway);

    public Task<CompatibilityCheckResult> RunAsync(
        GatewayConfiguration gateway,
        CompatibilityCheck check,
        CancellationToken cancellationToken = default)
    {
        if (!UsesCli(gateway))
            return http.RunAsync(gateway, check, cancellationToken);

        return check switch
        {
            CompatibilityCheck.AnthropicMessages => Task.FromResult(CompatibilityCheckResult.Skipped(check, CoveredByCli)),
            CompatibilityCheck.AnthropicStream => RunCliAsync(gateway, cancellationToken),
            _ => http.RunAsync(gateway, check, cancellationToken),
        };
    }

    private bool UsesCli(GatewayConfiguration gateway) =>
        Options.UseClaudeCodeCli
        && string.Equals(gateway.ProviderType, AnthropicProviderTypes.Subscription, StringComparison.OrdinalIgnoreCase)
        && cli.IsAvailable;

    private async Task<CompatibilityCheckResult> RunCliAsync(GatewayConfiguration gateway, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var result = await RunCliOrDescribeAsync(gateway, cancellationToken);
        return result with
        {
            DurationMs = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            Detail = CompatibilityText.Clean(result.Detail, SecretsOf(gateway)),
        };
    }

    private async Task<CompatibilityCheckResult> RunCliOrDescribeAsync(GatewayConfiguration gateway, CancellationToken cancellationToken)
    {
        if (!gateway.Credentials.TryGetValue(AnthropicAuth.OAuthTokenKey, out var token) || string.IsNullOrWhiteSpace(token))
            return Failed(null, $"the gateway has no '{AnthropicAuth.OAuthTokenKey}' credential");

        var run = await cli.RunAsync(Arguments(gateway.ModelId), Environment(token), Options.ClaudeCodeCliTimeout, cancellationToken);
        return Interpret(run, Options.ClaudeCodeCliTimeout);
    }

    internal static IReadOnlyList<string> Arguments(string modelId)
    {
        var arguments = new List<string> { "-p", Prompt, "--output-format", "json", "--max-turns", "1" };
        if (!string.IsNullOrWhiteSpace(modelId))
            arguments.AddRange(["--model", modelId]);

        return arguments;
    }

    private static Dictionary<string, string> Environment(string token) =>
        new() { ["CLAUDE_CODE_OAUTH_TOKEN"] = token };

    /// <summary>
    /// Reads <c>claude -p --output-format json</c>: one result object whose <c>is_error</c> says
    /// whether the prompt was answered and whose <c>result</c> is the reply, or the error text
    /// (<c>API Error: 401 {...}</c>, <c>Invalid API key</c>, ...).
    /// </summary>
    internal static CompatibilityCheckResult Interpret(ClaudeCodeCliRun run, TimeSpan timeout)
    {
        if (run.TimedOut)
            return Failed(null, $"Claude Code CLI did not finish within {timeout.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture)} s");

        if (ResultOf(run.StandardOutput) is not JsonObject result)
            return Failed(null, $"Claude Code CLI exited with code {run.ExitCode} and no result: {Snippet(FirstNonEmpty(run.StandardError, run.StandardOutput))}");

        var text = CompatibilityText.StringOf(result["result"]) ?? "";
        var isError = result["is_error"] is JsonValue flag && flag.TryGetValue<bool>(out var value) && value;
        if (!isError && run.ExitCode == 0)
            return CompatibilityCheckResult.Passed(CompatibilityCheck.AnthropicStream, 200, $"Claude Code CLI {CompatibilityText.Replied(text, []) ?? "answered"}");

        return Failed(StatusOf(text), $"Claude Code CLI: {Snippet(text.Length > 0 ? text : FirstNonEmpty(run.StandardError, run.StandardOutput))}");
    }

    // The JSON result is the last line that parses as an object of type "result".
    private static JsonObject? ResultOf(string stdout) =>
        stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Reverse()
            .Select(CompatibilityText.TryParse)
            .OfType<JsonObject>()
            .FirstOrDefault(json => CompatibilityText.StringOf(json["type"]) == "result");

    internal static int? StatusOf(string text)
    {
        var match = ApiErrorStatus().Match(text);
        if (match.Success)
            return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);

        return AuthenticationFailure().IsMatch(text) ? 401 : null;
    }

    private static CompatibilityCheckResult Failed(int? status, string detail) =>
        CompatibilityCheckResult.Failed(CompatibilityCheck.AnthropicStream, status, detail);

    private static string FirstNonEmpty(string first, string second) =>
        string.IsNullOrWhiteSpace(first) ? second : first;

    private static string Snippet(string text)
    {
        var collapsed = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return collapsed.Length <= 300 ? collapsed : collapsed[..300] + "…";
    }

    private static IReadOnlyList<string> SecretsOf(GatewayConfiguration gateway) =>
        gateway.Credentials
            .Where(entry => entry.Key != AnthropicAuth.BaseUrlKey && !string.IsNullOrWhiteSpace(entry.Value))
            .Select(entry => entry.Value)
            .ToList();

    [GeneratedRegex(@"API Error:\s*(\d{3})")]
    private static partial Regex ApiErrorStatus();

    [GeneratedRegex(@"invalid api key|oauth token (has )?expired|please run /login|authentication_error", RegexOptions.IgnoreCase)]
    private static partial Regex AuthenticationFailure();
}
