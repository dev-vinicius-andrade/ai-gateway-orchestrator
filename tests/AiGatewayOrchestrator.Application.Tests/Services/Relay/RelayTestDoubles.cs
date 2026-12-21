using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Application.Exceptions;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services.Relay;

/// <summary>
/// Upstream double: each gateway (by name) answers with a scripted reply; a script for one model
/// of a gateway (<see cref="ScriptModel"/>) wins over the gateway's own. Every request is recorded.
/// </summary>
internal sealed class ScriptedUpstream : IAnthropicMessagesUpstream
{
    private readonly Dictionary<string, Func<CancellationToken, Task<UpstreamReply>>> _scripts = [];
    private readonly List<UpstreamMessagesRequest> _requests = [];

    public IReadOnlyList<UpstreamMessagesRequest> Requests => _requests;

    public IEnumerable<UpstreamMessagesRequest> RequestsTo(string gatewayName) =>
        _requests.Where(request => request.Gateway.Name == gatewayName);

    public void Script(string gatewayName, Func<CancellationToken, Task<UpstreamReply>> reply) =>
        _scripts[gatewayName] = reply;

    /// <summary>Scripts the reply of one model of a gateway (the request's <c>ModelId</c>).</summary>
    public void ScriptModel(string gatewayName, string modelId, Func<CancellationToken, Task<UpstreamReply>> reply) =>
        _scripts[ModelKey(gatewayName, modelId)] = reply;

    /// <summary>The (gateway, model) of every request, in the order sent.</summary>
    public IReadOnlyList<string> SentModels => [.. _requests.Select(request => $"{request.Gateway.Name}/{request.ModelId}")];

    private static string ModelKey(string gatewayName, string? modelId) => $"{gatewayName}|{modelId}";

    /// <summary>Streams the events, then ends normally.</summary>
    public void Streams(string gatewayName, params ServerSentEvent[] events) =>
        Script(gatewayName, _ => Task.FromResult(UpstreamReply.Streaming(Play(events, Ending.End))));

    /// <summary>Streams the events, then the connection breaks.</summary>
    public void StreamsThenDrops(string gatewayName, params ServerSentEvent[] events) =>
        Script(gatewayName, _ => Task.FromResult(UpstreamReply.Streaming(Play(events, Ending.Drop))));

    /// <summary>Streams the events, then goes silent until cancelled.</summary>
    public void StreamsThenHangs(string gatewayName, params ServerSentEvent[] events) =>
        Script(gatewayName, _ => Task.FromResult(UpstreamReply.Streaming(Play(events, Ending.Hang))));

    public void Answers(string gatewayName, int statusCode, string body) =>
        Script(gatewayName, _ => Task.FromResult(UpstreamReply.Completed(statusCode, body, "application/json")));

    /// <summary>Answers with a complete reply after <paramref name="delay"/> (honouring cancellation).</summary>
    public void AnswersAfter(string gatewayName, TimeSpan delay, int statusCode, string body) =>
        Script(gatewayName, async cancellationToken =>
        {
            await Task.Delay(delay, cancellationToken);
            return UpstreamReply.Completed(statusCode, body, "application/json");
        });

    public void Throws(string gatewayName, Exception exception) =>
        Script(gatewayName, _ => Task.FromException<UpstreamReply>(exception));

    /// <summary>The n-th request to the gateway gets the n-th reply; the last one repeats.</summary>
    public void InTurn(string gatewayName, params Func<CancellationToken, Task<UpstreamReply>>[] replies)
    {
        var calls = 0;
        Script(gatewayName, cancellationToken => replies[Math.Min(Interlocked.Increment(ref calls) - 1, replies.Length - 1)](cancellationToken));
    }

    public static Func<CancellationToken, Task<UpstreamReply>> Status(int statusCode, string body = """{"type":"error","error":{"type":"api_error","message":"upstream trouble"}}""") =>
        _ => Task.FromResult(UpstreamReply.Completed(statusCode, body, "application/json"));

    public static Func<CancellationToken, Task<UpstreamReply>> Stream(params ServerSentEvent[] events) =>
        _ => Task.FromResult(UpstreamReply.Streaming(Play(events, Ending.End)));

    /// <summary>Streams the events, then the connection breaks.</summary>
    public static Func<CancellationToken, Task<UpstreamReply>> StreamThenDrop(params ServerSentEvent[] events) =>
        _ => Task.FromResult(UpstreamReply.Streaming(Play(events, Ending.Drop)));

    public void NeverAnswers(string gatewayName) =>
        Script(gatewayName, async cancellationToken =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("unreachable");
        });

    public Task<UpstreamReply> SendAsync(UpstreamMessagesRequest request, CancellationToken cancellationToken = default)
    {
        lock (_requests)
            _requests.Add(request);

        return _scripts.TryGetValue(ModelKey(request.Gateway.Name, request.ModelId), out var modelReply)
            || _scripts.TryGetValue(request.Gateway.Name, out modelReply)
            ? modelReply(cancellationToken)
            : throw new InvalidOperationException($"No script for gateway {request.Gateway.Name}");
    }

    private enum Ending
    {
        End,
        Drop,
        Hang,
    }

    private static async IAsyncEnumerable<ServerSentEvent> Play(
        IReadOnlyList<ServerSentEvent> events,
        Ending ending,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (var sseEvent in events)
        {
            await Task.Yield();
            yield return sseEvent;
        }

        if (ending == Ending.Drop)
            throw new UpstreamStreamInterruptedException("connection lost (IOException)");

        if (ending == Ending.Hang)
            await Task.Delay(Timeout.Infinite, cancellationToken);
    }
}

/// <summary>Client double: records the complete reply or every streamed event.</summary>
internal sealed class RecordingSink : IMessagesResponseSink
{
    private readonly List<ServerSentEvent> _events = [];

    public RelayReply? Reply { get; private set; }

    public IReadOnlyList<ServerSentEvent> Events => _events;

    /// <summary>Called after every written event (e.g. to simulate the client going away).</summary>
    public Action<ServerSentEvent>? AfterWrite { get; set; }

    public Task ReplyAsync(RelayReply reply, CancellationToken cancellationToken = default)
    {
        Assert.Empty(_events);
        Assert.Null(Reply);
        Reply = reply;
        return Task.CompletedTask;
    }

    public Task WriteEventAsync(ServerSentEvent sseEvent, CancellationToken cancellationToken = default)
    {
        Assert.Null(Reply);
        _events.Add(sseEvent);
        AfterWrite?.Invoke(sseEvent);
        return Task.CompletedTask;
    }

    public IEnumerable<string> EventNames => _events.Select(sseEvent => sseEvent.Event);

    public static JsonObject Data(ServerSentEvent sseEvent) => JsonNode.Parse(sseEvent.Data)!.AsObject();

    /// <summary>All text_delta text the client received for the block at <paramref name="index"/>.</summary>
    public string TextOf(int index) =>
        string.Concat(_events
            .Where(sseEvent => sseEvent.Event == "content_block_delta")
            .Select(Data)
            .Where(data => data["index"]!.GetValue<int>() == index && (string?)data["delta"]!["type"] == "text_delta")
            .Select(data => (string?)data["delta"]!["text"]));

    public IReadOnlyList<(string Event, int Index)> BlockEvents() =>
        [.. _events
            .Where(sseEvent => sseEvent.Event.StartsWith("content_block_", StringComparison.Ordinal))
            .Select(sseEvent => (sseEvent.Event, Data(sseEvent)["index"]!.GetValue<int>()))];

    /// <summary>
    /// One message_start first (after any keep-alive pings); block indexes 0, 1, 2, ... each started once, receiving deltas
    /// only while open, stopped once, one block open at a time; ends with one message_stop
    /// (or, when <paramref name="endsWithError"/>, with an error event).
    /// </summary>
    public void AssertWellFormed(bool endsWithError = false)
    {
        // Keep-alive pings written while the relay waited for its next round may come first.
        var message = _events.SkipWhile(sseEvent => sseEvent.Event == "ping").ToList();
        Assert.Equal("message_start", message[0].Event);
        Assert.Single(message, sseEvent => sseEvent.Event == "message_start");
        Assert.Equal(endsWithError ? "error" : "message_stop", message[^1].Event);
        Assert.Equal(endsWithError ? 0 : 1, message.Count(sseEvent => sseEvent.Event == "message_stop"));

        int? open = null;
        var next = 0;
        foreach (var (name, index) in BlockEvents())
            open = AssertBlockEvent(name, index, open, ref next);

        Assert.Null(open);
    }

    private static int? AssertBlockEvent(string name, int index, int? open, ref int next)
    {
        switch (name)
        {
            case "content_block_start":
                Assert.Null(open);
                Assert.Equal(next++, index);
                return index;
            case "content_block_delta":
                Assert.Equal(open, index);
                return open;
            default:
                Assert.Equal(open, index);
                return null;
        }
    }
}

/// <summary>Builders for upstream Anthropic stream events.</summary>
internal static class Sse
{
    public static ServerSentEvent MessageStart(string id = "msg_upstream_1") =>
        Event("message_start", new JsonObject
        {
            ["type"] = "message_start",
            ["message"] = new JsonObject
            {
                ["id"] = id,
                ["type"] = "message",
                ["role"] = "assistant",
                ["content"] = new JsonArray(),
                ["model"] = "claude-opus-5-5",
                ["stop_reason"] = null,
                ["usage"] = new JsonObject { ["input_tokens"] = 25, ["output_tokens"] = 1 },
            },
        });

    public static ServerSentEvent Ping() => Event("ping", new JsonObject { ["type"] = "ping" });

    public static ServerSentEvent TextStart(int index) =>
        BlockStart(index, new JsonObject { ["type"] = "text", ["text"] = "" });

    public static ServerSentEvent TextDelta(int index, string text) =>
        BlockDelta(index, new JsonObject { ["type"] = "text_delta", ["text"] = text });

    public static ServerSentEvent ThinkingStart(int index) =>
        BlockStart(index, new JsonObject { ["type"] = "thinking", ["thinking"] = "" });

    public static ServerSentEvent ThinkingDelta(int index, string thinking) =>
        BlockDelta(index, new JsonObject { ["type"] = "thinking_delta", ["thinking"] = thinking });

    public static ServerSentEvent SignatureDelta(int index, string signature) =>
        BlockDelta(index, new JsonObject { ["type"] = "signature_delta", ["signature"] = signature });

    public static ServerSentEvent ToolUseStart(int index, string id, string name = "Bash") =>
        BlockStart(index, new JsonObject { ["type"] = "tool_use", ["id"] = id, ["name"] = name, ["input"] = new JsonObject() });

    public static ServerSentEvent InputJsonDelta(int index, string partialJson) =>
        BlockDelta(index, new JsonObject { ["type"] = "input_json_delta", ["partial_json"] = partialJson });

    public static ServerSentEvent BlockStop(int index) =>
        Event("content_block_stop", new JsonObject { ["type"] = "content_block_stop", ["index"] = index });

    public static ServerSentEvent MessageDelta(string stopReason, int outputTokens) =>
        Event("message_delta", new JsonObject
        {
            ["type"] = "message_delta",
            ["delta"] = new JsonObject { ["stop_reason"] = stopReason, ["stop_sequence"] = null },
            ["usage"] = new JsonObject { ["output_tokens"] = outputTokens },
        });

    public static ServerSentEvent MessageStop() => Event("message_stop", new JsonObject { ["type"] = "message_stop" });

    public static ServerSentEvent Error(string errorType) =>
        Event("error", new JsonObject
        {
            ["type"] = "error",
            ["error"] = new JsonObject { ["type"] = errorType, ["message"] = "Overloaded" },
        });

    /// <summary>A complete text-only reply on one gateway.</summary>
    public static ServerSentEvent[] TextReply(string id, int outputTokens, params string[] deltas) =>
        [
            MessageStart(id),
            TextStart(0),
            .. deltas.Select(delta => TextDelta(0, delta)),
            BlockStop(0),
            MessageDelta("end_turn", outputTokens),
            MessageStop(),
        ];

    private static ServerSentEvent BlockStart(int index, JsonObject contentBlock) =>
        Event("content_block_start", new JsonObject { ["type"] = "content_block_start", ["index"] = index, ["content_block"] = contentBlock });

    private static ServerSentEvent BlockDelta(int index, JsonObject delta) =>
        Event("content_block_delta", new JsonObject { ["type"] = "content_block_delta", ["index"] = index, ["delta"] = delta });

    private static ServerSentEvent Event(string name, JsonObject data) => new(name, data.ToJsonString());
}
