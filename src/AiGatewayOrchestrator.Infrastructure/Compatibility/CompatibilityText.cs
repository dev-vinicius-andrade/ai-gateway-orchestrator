using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AiGatewayOrchestrator.Infrastructure.Compatibility;

/// <summary>
/// Turns what a probed service sent back into a short, secret-free detail: every stored
/// secret is replaced by <c>***</c> before anything is cut (so a cut never leaves part of a key
/// behind), whitespace is collapsed and the result is capped.
/// </summary>
internal static partial class CompatibilityText
{
    public const int MaxDetailLength = 300;
    public const int MaxBodySnippetLength = 120;
    public const int MaxReplyLength = 40;
    public const string Mask = "***";

    /// <summary>Masks, collapses and caps a detail at <see cref="MaxDetailLength"/>.</summary>
    public static string? Clean(string? text, IReadOnlyList<string> secrets) =>
        text is null ? null : Cut(Collapse(MaskSecrets(text, secrets)), MaxDetailLength);

    /// <summary>
    /// "HTTP 404", or "HTTP 404: &lt;upstream error (type: message) or start of the body&gt;",
    /// followed by the diagnostic response headers in parentheses when there are any.
    /// </summary>
    public static string DescribeHttpError(int status, string body, IReadOnlyList<string> secrets, string? diagnostics = null)
    {
        var parsed = TryParse(body);
        var reason = (AnthropicErrorOf(parsed) ?? ErrorMessageOf(parsed)) is { } message
            ? Clean(message, secrets)!
            : Snippet(body, secrets);
        var text = reason.Length == 0 ? $"HTTP {status}" : $"HTTP {status}: {reason}";
        return string.IsNullOrWhiteSpace(diagnostics) ? text : $"{text} ({diagnostics})";
    }

    /// <summary>The first <see cref="MaxBodySnippetLength"/> characters of a body, masked and collapsed.</summary>
    public static string Snippet(string body, IReadOnlyList<string> secrets) =>
        Cut(Collapse(MaskSecrets(body, secrets)), MaxBodySnippetLength);

    /// <summary>"replied: ok", or null when the reply had no text.</summary>
    public static string? Replied(string? reply, IReadOnlyList<string> secrets) =>
        string.IsNullOrWhiteSpace(reply) ? null : $"replied: {Cut(Collapse(MaskSecrets(reply, secrets)), MaxReplyLength)}";

    public static JsonNode? TryParse(string text)
    {
        try
        {
            return JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary><c>error.message</c> (Anthropic and OpenAI error shape) or a string <c>error</c>; null otherwise.</summary>
    public static string? ErrorMessageOf(JsonNode? node) => node is JsonObject json ? json["error"] switch
    {
        JsonObject error => StringOf(error["message"]),
        JsonValue error => StringOf(error),
        _ => null,
    } : null;

    /// <summary><c>"type: message"</c> of an Anthropic error object (<c>{"type":"error","error":{...}}</c>); null when it has neither.</summary>
    public static string? AnthropicErrorOf(JsonNode? node)
    {
        if (node is not JsonObject json || json["error"] is not JsonObject error)
            return null;

        var parts = new[] { StringOf(error["type"]), StringOf(error["message"]) }.Where(part => !string.IsNullOrWhiteSpace(part)).ToList();
        return parts.Count == 0 ? null : string.Join(": ", parts);
    }

    public static string? StringOf(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static string MaskSecrets(string text, IReadOnlyList<string> secrets) =>
        secrets.Aggregate(text, (masked, secret) => masked.Replace(secret, Mask, StringComparison.Ordinal));

    private static string Collapse(string text) => Whitespace().Replace(text, " ").Trim();

    private static string Cut(string text, int maxLength) =>
        text.Length <= maxLength ? text : text[..maxLength];

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
