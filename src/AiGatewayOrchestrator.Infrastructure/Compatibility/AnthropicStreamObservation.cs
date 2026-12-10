using System.Text;
using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Application.Models;

namespace AiGatewayOrchestrator.Infrastructure.Compatibility;

/// <summary>How reading a probed event stream stopped.</summary>
internal enum StreamEnd
{
    /// <summary>message_stop or an error event arrived.</summary>
    Finished,

    /// <summary>The service closed the stream.</summary>
    Ended,

    /// <summary>The check's deadline passed.</summary>
    TimedOut,

    /// <summary>The connection broke mid-stream.</summary>
    ConnectionLost,
}

/// <summary>
/// What a probed Anthropic event stream delivered, so a failure can say what was seen
/// ("only ping events, no message_start within 30 s"). A stream passes with
/// <c>message_start</c>, at least one <c>content_block_delta</c> and <c>message_stop</c> (or
/// <c>message_delta</c>, the last event before it). Events are named by their payload
/// <c>type</c>, falling back to the SSE event name.
/// </summary>
internal sealed class AnthropicStreamObservation
{
    private const int MaxEventNamesShown = 3;

    private readonly List<string> _eventNames = [];
    private readonly StringBuilder _text = new();
    private int _events;
    private int _pings;
    private int _deltas;
    private bool _messageStart;
    private bool _messageDelta;
    private bool _messageStop;
    private string? _error;

    /// <summary>message_stop or an error event arrived: nothing more to read.</summary>
    public bool IsFinished => _messageStop || _error is not null;

    public bool IsComplete => _error is null && _messageStart && _deltas > 0 && (_messageStop || _messageDelta);

    /// <summary>The start of the streamed text (for a "replied: ok" note).</summary>
    public string Text => _text.ToString();

    public void Observe(ServerSentEvent sseEvent)
    {
        var data = CompatibilityText.TryParse(sseEvent.Data) as JsonObject;
        var name = CompatibilityText.StringOf(data?["type"]) ?? sseEvent.Event;
        _events++;
        RememberName(name);

        switch (name)
        {
            case "ping": _pings++; break;
            case "message_start": _messageStart = true; break;
            case "content_block_delta": ObserveDelta(data); break;
            case "message_delta": _messageDelta = true; break;
            case "message_stop": _messageStop = true; break;
            case "error": _error = CompatibilityText.AnthropicErrorOf(data) ?? "no details"; break;
        }
    }

    /// <summary>What went wrong, from what was seen and how reading stopped.</summary>
    public string DescribeFailure(StreamEnd end, string deadline)
    {
        if (_error is not null)
            return $"error event: {_error}";

        var gap = DescribeGap();
        return (end, gap.Seen) switch
        {
            (StreamEnd.TimedOut, null) => $"no events within {deadline}",
            (StreamEnd.TimedOut, _) => $"{gap.Seen}, no {gap.Missing} within {deadline}",
            (StreamEnd.ConnectionLost, null) => "connection lost before any event",
            (StreamEnd.ConnectionLost, _) => $"connection lost after {gap.Seen}, no {gap.Missing}",
            (_, null) => "stream ended without any event",
            _ => $"stream ended after {gap.Seen} without {gap.Missing}",
        };
    }

    private StreamGap DescribeGap() => this switch
    {
        { _events: 0 } => new StreamGap(null, "any event"),
        { _messageStart: false } when _pings == _events => new StreamGap("only ping events", "message_start"),
        { _messageStart: false } => new StreamGap($"events {string.Join(", ", _eventNames)}", "message_start"),
        { _deltas: 0 } => new StreamGap("message_start", "text"),
        _ => new StreamGap("text", "message_stop"),
    };

    private void ObserveDelta(JsonObject? data)
    {
        _deltas++;
        if (_text.Length < CompatibilityText.MaxReplyLength && data?["delta"] is JsonObject delta)
            _text.Append(CompatibilityText.StringOf(delta["text"]));
    }

    private void RememberName(string name)
    {
        if (_eventNames.Count < MaxEventNamesShown && !_eventNames.Contains(name))
            _eventNames.Add(name);
    }

    private sealed record StreamGap(string? Seen, string Missing);
}
