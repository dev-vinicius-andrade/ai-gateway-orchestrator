using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AiGatewayOrchestrator.Application.Services.Relay;

/// <summary>
/// A content block as the client has received it so far, rebuilt from its start event and
/// deltas, so a continuation request can show the next gateway exactly what was already
/// written (text, thinking with its signature, tool calls with parsed input).
/// </summary>
internal sealed class ClientContentBlock
{
    private readonly JsonObject _start;
    private readonly StringBuilder _text = new();
    private readonly StringBuilder _thinking = new();
    private readonly StringBuilder _partialJson = new();
    private string? _signature;

    public ClientContentBlock(int index, JsonObject contentBlock)
    {
        Index = index;
        _start = contentBlock.DeepClone().AsObject();
        Type = RelayJson.GetString(_start, "type") ?? "";
    }

    /// <summary>The block's index in the client's message (owned by the relay, not the upstream).</summary>
    public int Index { get; }

    public string Type { get; }

    /// <summary>False once the client received this block's <c>content_block_stop</c>.</summary>
    public bool IsOpen { get; private set; } = true;

    public bool IsToolUse => Type == "tool_use";

    public void Close() => IsOpen = false;

    public void Apply(JsonObject? delta)
    {
        switch (RelayJson.GetString(delta, "type"))
        {
            case "text_delta": _text.Append(RelayJson.GetString(delta, "text")); break;
            case "thinking_delta": _thinking.Append(RelayJson.GetString(delta, "thinking")); break;
            case "signature_delta": _signature = RelayJson.GetString(delta, "signature"); break;
            case "input_json_delta": _partialJson.Append(RelayJson.GetString(delta, "partial_json")); break;
        }
    }

    /// <summary>
    /// The block as an assistant content block of a continuation request, or null when it
    /// carries nothing worth repeating (empty text). Text is trimmed of trailing whitespace
    /// (the API rejects assistant text ending in whitespace) and loses its citations, which
    /// only make sense against the original documents.
    /// </summary>
    public JsonObject? ToContinuationContent() => Type switch
    {
        "text" => ToTextContent(),
        "thinking" => ToThinkingContent(),
        _ => ToGenericContent(),
    };

    private JsonObject? ToTextContent()
    {
        var text = (RelayJson.GetString(_start, "text") + _text).TrimEnd();
        return text.Length == 0 ? null : new JsonObject { ["type"] = "text", ["text"] = text };
    }

    private JsonObject ToThinkingContent() =>
        new()
        {
            ["type"] = "thinking",
            ["thinking"] = RelayJson.GetString(_start, "thinking") + _thinking,
            ["signature"] = _signature ?? RelayJson.GetString(_start, "signature"),
        };

    // tool_use, redacted_thinking, server tool blocks, ...: the start block carries everything
    // except a streamed input, which arrives as input_json_delta fragments.
    private JsonObject ToGenericContent()
    {
        var block = _start.DeepClone().AsObject();
        var input = ParseStreamedInput();
        if (input is not null)
            block["input"] = input;

        return block;
    }

    private JsonNode? ParseStreamedInput()
    {
        if (_partialJson.Length == 0)
            return null;

        try
        {
            return JsonNode.Parse(_partialJson.ToString());
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
