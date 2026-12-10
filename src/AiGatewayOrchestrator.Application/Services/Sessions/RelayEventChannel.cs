using System.Threading.Channels;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Records;
using Microsoft.Extensions.Logging;

namespace AiGatewayOrchestrator.Application.Services.Sessions;

/// <summary>
/// The in-memory queue between the relay and the background event writer (register as a
/// singleton). <see cref="Record"/> never blocks: when the queue is full the oldest event is
/// dropped and a warning is logged. Events are stamped with strictly increasing microsecond
/// times in the order they are queued, so <c>after</c> polling never skips one and a call's
/// events keep their order.
/// </summary>
public sealed class RelayEventChannel : IRelayEventRecorder
{
    public const int DefaultCapacity = 10_000;

    private static readonly TimeSpan Resolution = TimeSpan.FromMicroseconds(1);

    private readonly Channel<RelayEvent> _channel;
    private readonly Lock _gate = new();
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<RelayEventChannel> _logger;
    private DateTimeOffset _lastStamp = DateTimeOffset.MinValue;
    private long _dropped;

    public RelayEventChannel(TimeProvider timeProvider, ILogger<RelayEventChannel> logger)
        : this(timeProvider, logger, DefaultCapacity)
    {
    }

    internal RelayEventChannel(TimeProvider timeProvider, ILogger<RelayEventChannel> logger, int capacity)
    {
        _timeProvider = timeProvider;
        _logger = logger;
        _channel = Channel.CreateBounded<RelayEvent>(
            new BoundedChannelOptions(capacity) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true },
            OnDropped);
    }

    /// <summary>The background writer's end of the queue.</summary>
    public ChannelReader<RelayEvent> Reader => _channel.Reader;

    /// <summary>Events dropped because the queue was full, since start.</summary>
    public long DroppedCount => Interlocked.Read(ref _dropped);

    public void Record(RelayCallContext call, RelayEventDraft draft)
    {
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(draft);

        using var scope = _gate.EnterScope();
        _channel.Writer.TryWrite(draft.ToEvent(call, NextStamp()));
    }

    /// <summary>Stops accepting events; the writer drains what is queued and ends.</summary>
    public void Complete() => _channel.Writer.TryComplete();

    private DateTimeOffset NextStamp()
    {
        var now = TruncateToMicroseconds(_timeProvider.GetUtcNow().ToUniversalTime());
        _lastStamp = now > _lastStamp ? now : _lastStamp + Resolution;
        return _lastStamp;
    }

    private static DateTimeOffset TruncateToMicroseconds(DateTimeOffset value) =>
        new(value.Ticks - value.Ticks % Resolution.Ticks, TimeSpan.Zero);

    // First drop and every thousandth one after it: a stalled writer must not flood the log.
    private void OnDropped(RelayEvent dropped)
    {
        var count = Interlocked.Increment(ref _dropped);
        if (count == 1 || count % 1000 == 0)
            _logger.LogWarning("Session event queue is full; dropped the oldest event ({DroppedCount} dropped so far)", count);
    }
}
