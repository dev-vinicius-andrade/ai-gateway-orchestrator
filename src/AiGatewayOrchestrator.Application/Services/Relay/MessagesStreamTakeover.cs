using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Application.Exceptions;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.Services.Relay;

/// <summary>
/// Turns the event streams of one or more gateways into ONE well-formed Messages stream for
/// the client. Pure state machine (no I/O): the relay feeds it upstream events and writes the
/// events it returns.
/// <list type="bullet">
/// <item><c>message_start</c> is forwarded once; later gateways' starts are skipped.</item>
/// <item>Text blocks stream live. Every other block type (thinking, tool_use, ...) is held
/// back until its <c>content_block_stop</c> and then delivered whole, so an interruption never
/// leaves the client with half a tool call or a thinking block without its signature.</item>
/// <item>Client block indexes belong to the relay: 0, 1, 2, ... across gateways.</item>
/// <item><c>message_delta</c> is held until <c>message_stop</c>, so only the gateway that
/// finishes the reply decides the stop reason.</item>
/// </list>
/// </summary>
internal sealed class MessagesStreamTakeover
{
    private readonly List<ClientContentBlock> _delivered = [];
    private Dictionary<int, AttemptBlock> _attemptBlocks = [];
    private ClientContentBlock? _openText;
    private bool _awaitingFirstBlock;
    private ServerSentEvent? _heldMessageDelta;
    private string? _heldStopReason;
    private TokenUsage _previousAttemptsUsage = TokenUsage.None;

    /// <summary>True once <c>message_start</c> went to the client (the response is committed).</summary>
    public bool Committed { get; private set; }

    /// <summary>True once the client received <c>message_stop</c>.</summary>
    public bool Completed { get; private set; }

    /// <summary>
    /// Tokens the current gateway reported so far, reset by <see cref="BeginAttempt"/>.
    /// <c>message_start</c> (forwarded or not) carries the input and cache counts;
    /// <c>message_delta</c> carries the cumulative output and may repeat or correct them (some
    /// services send zeros first), so the larger value of each count is kept.
    /// </summary>
    public TokenUsage AttemptUsage { get; private set; } = TokenUsage.None;

    /// <summary>Output tokens of every gateway of the reply, from their <c>message_delta</c> events.</summary>
    public int OutputTokens => _previousAttemptsUsage.Plus(AttemptUsage).OutputTokens ?? 0;

    /// <summary>The stop reason the client received; null until the message is completed.</summary>
    public string? StopReason { get; private set; }

    /// <summary>How many content blocks the client has received (started), across gateways.</summary>
    public int DeliveredBlockCount => _delivered.Count;

    public bool ToolUseDelivered => _delivered.Exists(block => block.IsToolUse);

    /// <summary>
    /// True once the current gateway sent its <c>message_delta</c>: the reply is complete and
    /// only <c>message_stop</c> is missing, so a takeover would only risk duplicated text.
    /// </summary>
    public bool MessageDeltaReceived => _heldMessageDelta is not null;

    /// <summary>
    /// The body for the next gateway: the original one while nothing was delivered, else the
    /// continuation body carrying the delivered blocks.
    /// </summary>
    public JsonObject BuildAttemptBody(JsonObject originalBody) =>
        ContinuationBody.Build(originalBody, _delivered);

    /// <summary>Starts reading a new gateway's stream: upstream indexes and held events are per gateway.</summary>
    public void BeginAttempt()
    {
        _attemptBlocks = [];
        _awaitingFirstBlock = true;
        _heldMessageDelta = null;
        _heldStopReason = null;
        _previousAttemptsUsage = _previousAttemptsUsage.Plus(AttemptUsage);
        AttemptUsage = TokenUsage.None;
    }

    /// <summary>
    /// Accepts one upstream event and returns the events to send to the client (possibly none).
    /// Throws <see cref="UpstreamStreamInterruptedException"/> for an upstream <c>error</c>
    /// event or a stream that breaks the protocol.
    /// </summary>
    public IReadOnlyList<ServerSentEvent> Accept(ServerSentEvent upstreamEvent)
    {
        var data = RelayJson.ParseEventData(upstreamEvent);

        return ResolveType(upstreamEvent, data) switch
        {
            "message_start" => OnMessageStart(upstreamEvent, data),
            "content_block_start" => OnBlockStart(data),
            "content_block_delta" => OnBlockDelta(data),
            "content_block_stop" => OnBlockStop(data),
            "message_delta" => OnMessageDelta(upstreamEvent, data),
            "message_stop" => OnMessageStop(upstreamEvent),
            "ping" => Committed ? [upstreamEvent] : [],
            "error" => throw new UpstreamStreamInterruptedException(DescribeErrorEvent(data)),
            _ => [],
        };
    }

    /// <summary>
    /// Ends the message after an interruption once a tool call was delivered: the client
    /// runs the tools and sends the next turn, so the reply is usable as it stands.
    /// </summary>
    public IReadOnlyList<ServerSentEvent> FinishWithToolUse()
    {
        var closing = CloseOpenText();
        Completed = true;
        StopReason = "tool_use";

        var messageDelta = new JsonObject
        {
            ["type"] = "message_delta",
            ["delta"] = new JsonObject { ["stop_reason"] = "tool_use", ["stop_sequence"] = null },
            ["usage"] = new JsonObject { ["output_tokens"] = OutputTokens },
        };

        return [.. closing, RelayJson.ToEvent("message_delta", messageDelta), RelayJson.ToEvent("message_stop", new JsonObject { ["type"] = "message_stop" })];
    }

    /// <summary>
    /// Ends the message after an interruption that came after the gateway's
    /// <c>message_delta</c>: close the open text, send the held <c>message_delta</c> (its stop
    /// reason and usage) and a synthesized <c>message_stop</c>.
    /// </summary>
    public IReadOnlyList<ServerSentEvent> FinishAfterMessageDelta()
    {
        var messageDelta = _heldMessageDelta
            ?? throw new InvalidOperationException("No message_delta was received from the current gateway.");
        var closing = CloseOpenText();
        Completed = true;
        StopReason = _heldStopReason;

        return [.. closing, messageDelta, RelayJson.ToEvent("message_stop", new JsonObject { ["type"] = "message_stop" })];
    }

    /// <summary>Ends a committed stream when no gateway can finish it: close the open text, then an <c>error</c> event.</summary>
    public IReadOnlyList<ServerSentEvent> Fail(string message) =>
        [.. CloseOpenText(), new ServerSentEvent("error", RelayReply.ToErrorJson("overloaded_error", message))];

    private static string ResolveType(ServerSentEvent upstreamEvent, JsonObject data) =>
        upstreamEvent.Event is "message" or "" ? RelayJson.GetString(data, "type") ?? "" : upstreamEvent.Event;

    private IReadOnlyList<ServerSentEvent> OnMessageStart(ServerSentEvent upstreamEvent, JsonObject data)
    {
        var usage = (data["message"] as JsonObject)?["usage"] as JsonObject;
        // The output count of a message_start is a placeholder: only message_delta reports it.
        AttemptUsage = AttemptUsage.Max(RelayJson.GetTokenUsage(usage) with { OutputTokens = null });
        if (Committed)
            return [];

        Committed = true;
        return [upstreamEvent];
    }

    private IReadOnlyList<ServerSentEvent> OnBlockStart(JsonObject data)
    {
        EnsureCommitted();
        var upstreamIndex = ReadIndex(data);
        var contentBlock = data["content_block"] as JsonObject
            ?? throw new UpstreamStreamInterruptedException("content_block_start without a content block");
        var isFirstBlock = _awaitingFirstBlock;
        _awaitingFirstBlock = false;

        if (RelayJson.GetString(contentBlock, "type") != "text")
            return Buffer(upstreamIndex, data);

        if (isFirstBlock && _openText is not null)
            return MergeIntoOpenText(upstreamIndex, contentBlock);

        return StartLiveText(upstreamIndex, data, contentBlock);
    }

    private IReadOnlyList<ServerSentEvent> Buffer(int upstreamIndex, JsonObject startData)
    {
        _attemptBlocks[upstreamIndex] = AttemptBlock.Buffered(startData);
        return [];
    }

    // The continuation's first text block continues the client's open block: no new start,
    // its deltas go to the open index and its stop closes the open block.
    private IReadOnlyList<ServerSentEvent> MergeIntoOpenText(int upstreamIndex, JsonObject contentBlock)
    {
        var openText = _openText!;
        _attemptBlocks[upstreamIndex] = AttemptBlock.Live(openText);
        var initialText = RelayJson.GetString(contentBlock, "text");

        return string.IsNullOrEmpty(initialText) ? [] : [TextDeltaEvent(openText, initialText)];
    }

    private IReadOnlyList<ServerSentEvent> StartLiveText(int upstreamIndex, JsonObject startData, JsonObject contentBlock)
    {
        var closing = CloseOpenText();
        var block = Deliver(contentBlock);
        _openText = block;
        _attemptBlocks[upstreamIndex] = AttemptBlock.Live(block);

        return [.. closing, WithIndex("content_block_start", startData, block.Index)];
    }

    private IReadOnlyList<ServerSentEvent> OnBlockDelta(JsonObject data)
    {
        EnsureCommitted();
        if (!_attemptBlocks.TryGetValue(ReadIndex(data), out var block))
            return [];

        if (block.LiveText is not { } live)
            return block.Hold(data);

        if (!live.IsOpen)
            return [];

        live.Apply(data["delta"] as JsonObject);
        return [WithIndex("content_block_delta", data, live.Index)];
    }

    private IReadOnlyList<ServerSentEvent> OnBlockStop(JsonObject data)
    {
        EnsureCommitted();
        if (!_attemptBlocks.Remove(ReadIndex(data), out var block))
            return [];

        return block.LiveText is { } live ? StopLiveText(live, data) : DeliverBuffered(block);
    }

    private IReadOnlyList<ServerSentEvent> StopLiveText(ClientContentBlock live, JsonObject data)
    {
        if (!live.IsOpen)
            return [];

        live.Close();
        if (ReferenceEquals(_openText, live))
            _openText = null;

        return [WithIndex("content_block_stop", data, live.Index)];
    }

    private IReadOnlyList<ServerSentEvent> DeliverBuffered(AttemptBlock buffered)
    {
        var closing = CloseOpenText();
        var block = Deliver((JsonObject)buffered.StartData!["content_block"]!);
        buffered.Deltas.ForEach(delta => block.Apply(delta["delta"] as JsonObject));
        block.Close();

        return
        [
            .. closing,
            WithIndex("content_block_start", buffered.StartData, block.Index),
            .. buffered.Deltas.Select(delta => WithIndex("content_block_delta", delta, block.Index)),
            RelayJson.ToEvent("content_block_stop", new JsonObject { ["type"] = "content_block_stop", ["index"] = block.Index }),
        ];
    }

    private IReadOnlyList<ServerSentEvent> OnMessageDelta(ServerSentEvent upstreamEvent, JsonObject data)
    {
        EnsureCommitted();
        AttemptUsage = AttemptUsage.Max(RelayJson.GetTokenUsage(data["usage"] as JsonObject));
        _heldMessageDelta = upstreamEvent;
        _heldStopReason = RelayJson.GetString(data["delta"] as JsonObject, "stop_reason");
        return [];
    }

    private IReadOnlyList<ServerSentEvent> OnMessageStop(ServerSentEvent upstreamEvent)
    {
        EnsureCommitted();
        var closing = CloseOpenText();
        Completed = true;
        StopReason = _heldStopReason;

        return _heldMessageDelta is { } messageDelta
            ? [.. closing, messageDelta, upstreamEvent]
            : [.. closing, upstreamEvent];
    }

    private ClientContentBlock Deliver(JsonObject contentBlock)
    {
        var block = new ClientContentBlock(_delivered.Count, contentBlock);
        _delivered.Add(block);
        return block;
    }

    private IReadOnlyList<ServerSentEvent> CloseOpenText()
    {
        if (_openText is not { } openText)
            return [];

        openText.Close();
        _openText = null;
        return [RelayJson.ToEvent("content_block_stop", new JsonObject { ["type"] = "content_block_stop", ["index"] = openText.Index })];
    }

    private void EnsureCommitted()
    {
        if (!Committed)
            throw new UpstreamStreamInterruptedException("stream sent content before message_start");
    }

    private static ServerSentEvent TextDeltaEvent(ClientContentBlock block, string text)
    {
        var delta = new JsonObject { ["type"] = "text_delta", ["text"] = text };
        block.Apply(delta);
        return RelayJson.ToEvent("content_block_delta", new JsonObject
        {
            ["type"] = "content_block_delta",
            ["index"] = block.Index,
            ["delta"] = delta,
        });
    }

    private static ServerSentEvent WithIndex(string eventName, JsonObject data, int clientIndex)
    {
        data["index"] = clientIndex;
        return RelayJson.ToEvent(eventName, data);
    }

    private static int ReadIndex(JsonObject data) =>
        RelayJson.GetInt(data, "index") ?? throw new UpstreamStreamInterruptedException("content block event without an index");

    private static string DescribeErrorEvent(JsonObject data)
    {
        var errorType = RelayJson.GetString(data["error"] as JsonObject, "type");
        return errorType is null ? "upstream error event" : $"upstream error event ({errorType})";
    }

    /// <summary>One upstream block of the current gateway: streamed live into a client text block, or held back.</summary>
    private sealed class AttemptBlock
    {
        private AttemptBlock(ClientContentBlock? liveText, JsonObject? startData)
        {
            LiveText = liveText;
            StartData = startData;
        }

        public ClientContentBlock? LiveText { get; }

        public JsonObject? StartData { get; }

        public List<JsonObject> Deltas { get; } = [];

        public static AttemptBlock Live(ClientContentBlock block) => new(block, startData: null);

        public static AttemptBlock Buffered(JsonObject startData) => new(liveText: null, startData);

        public IReadOnlyList<ServerSentEvent> Hold(JsonObject deltaData)
        {
            Deltas.Add(deltaData);
            return [];
        }
    }
}
