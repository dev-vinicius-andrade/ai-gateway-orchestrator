using System.Text.Json.Nodes;

namespace AiGatewayOrchestrator.Application.Services.Relay;

/// <summary>
/// Builds the request body for the gateway that takes over an interrupted reply: the original
/// body with the already delivered content appended as an assistant turn, followed by a user
/// turn asking to continue. Assistant prefill (ending on the assistant turn) is avoided on
/// purpose: recent models reject it.
/// </summary>
internal static class ContinuationBody
{
    public const string ContinueInstruction =
        "Your previous reply was cut off by a connection failure right after the content above. " +
        "Continue exactly where it stopped. Do not repeat anything already written and do not mention the interruption.";

    /// <summary>
    /// The original body untouched when nothing worth repeating was delivered (for example
    /// only an empty text block), so the next gateway simply answers from scratch.
    /// </summary>
    public static JsonObject Build(JsonObject originalBody, IEnumerable<ClientContentBlock> deliveredBlocks)
    {
        var content = deliveredBlocks
            .Select(block => block.ToContinuationContent())
            .OfType<JsonNode>()
            .ToArray();

        return content.Length == 0 ? originalBody : AppendTurns(originalBody, content);
    }

    private static JsonObject AppendTurns(JsonObject originalBody, JsonNode[] assistantContent)
    {
        var body = originalBody.DeepClone().AsObject();
        var messages = EnsureMessagesArray(body);

        messages.Add(new JsonObject { ["role"] = "assistant", ["content"] = new JsonArray(assistantContent) });
        messages.Add(new JsonObject
        {
            ["role"] = "user",
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = ContinueInstruction }),
        });

        return body;
    }

    private static JsonArray EnsureMessagesArray(JsonObject body)
    {
        if (body["messages"] is JsonArray messages)
            return messages;

        JsonArray created = [];
        body["messages"] = created;
        return created;
    }
}
