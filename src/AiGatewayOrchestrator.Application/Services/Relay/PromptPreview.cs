using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.Services.Relay;

/// <summary>
/// The text shown for a request on its session timeline: the last text block of the user turns
/// (newest turn first), whitespace collapsed, at most <see cref="RelayEvent.MaxPromptPreviewLength"/>
/// characters. Claude Code's injected <c>&lt;system-reminder&gt;</c> blocks are skipped. Stored only, never logged.
/// </summary>
internal static partial class PromptPreview
{
    private const string SystemReminderTag = "<system-reminder>";

    public static string? From(JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);

        if (body["messages"] is not JsonArray messages)
            return null;

        return messages
            .OfType<JsonObject>()
            .Reverse()
            .Where(message => RelayJson.GetString(message, "role") == "user")
            .Select(message => LastTextOf(message["content"]))
            .FirstOrDefault(text => text is not null);
    }

    private static string? LastTextOf(JsonNode? content) => content switch
    {
        JsonValue value when value.TryGetValue<string>(out var text) => Shorten(text),
        JsonArray blocks => blocks.OfType<JsonObject>().Reverse().Select(TextOfBlock).FirstOrDefault(text => text is not null),
        _ => null,
    };

    private static string? TextOfBlock(JsonObject block) =>
        RelayJson.GetString(block, "type") == "text" ? Shorten(RelayJson.GetString(block, "text")) : null;

    private static string? Shorten(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.TrimStart().StartsWith(SystemReminderTag, StringComparison.Ordinal))
            return null;

        var collapsed = Whitespace().Replace(text.Trim(), " ");
        return collapsed.Length <= RelayEvent.MaxPromptPreviewLength ? collapsed : collapsed[..RelayEvent.MaxPromptPreviewLength];
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
