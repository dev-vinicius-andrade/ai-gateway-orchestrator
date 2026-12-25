using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Application.Exceptions;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.Services.Relay;

/// <summary>JSON helpers shared by the stream takeover pieces.</summary>
internal static class RelayJson
{
    /// <summary>
    /// Relaxed escaping keeps non-ASCII text (accents, emoji, CJK) as-is instead of
    /// <c>\uXXXX</c> sequences, so re-serialized events stay as close to the upstream ones as possible.
    /// </summary>
    public static readonly JsonSerializerOptions SerializerOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>An unreadable event means the stream is broken: it surfaces as an interruption.</summary>
    public static JsonObject ParseEventData(ServerSentEvent sseEvent)
    {
        try
        {
            return JsonNode.Parse(sseEvent.Data) as JsonObject
                ?? throw new UpstreamStreamInterruptedException($"'{sseEvent.Event}' event carried no JSON object");
        }
        catch (JsonException ex)
        {
            throw new UpstreamStreamInterruptedException($"unreadable '{sseEvent.Event}' event", ex);
        }
    }

    public static ServerSentEvent ToEvent(string eventName, JsonObject data) =>
        new(eventName, data.ToJsonString(SerializerOptions));

    public static string? GetString(JsonObject? node, string propertyName) =>
        node?[propertyName] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    public static int? GetInt(JsonObject? node, string propertyName) =>
        node?[propertyName] is JsonValue value && value.TryGetValue<int>(out var number) ? number : null;

    /// <summary>The counts of an Anthropic <c>usage</c> object; a missing or unusable one is null.</summary>
    public static TokenUsage GetTokenUsage(JsonObject? usage) =>
        new(
            GetTokenCount(usage, "input_tokens"),
            GetTokenCount(usage, "cache_read_input_tokens"),
            GetTokenCount(usage, "cache_creation_input_tokens"),
            GetTokenCount(usage, "output_tokens"));

    private static int? GetTokenCount(JsonObject? usage, string propertyName) =>
        GetInt(usage, propertyName) is >= 0 and var count ? count : null;
}
