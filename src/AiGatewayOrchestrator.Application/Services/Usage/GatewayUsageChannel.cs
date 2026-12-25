using System.Threading.Channels;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Records;
using Microsoft.Extensions.Logging;

namespace AiGatewayOrchestrator.Application.Services.Usage;

/// <summary>
/// The in-memory queue between the routers and the background usage writer (register as a
/// singleton). <see cref="RecordAttempt"/> never blocks: when the queue is full the oldest
/// usage is dropped and a warning is logged. The day is fixed when the usage is queued.
/// </summary>
public sealed class GatewayUsageChannel : IGatewayUsageRecorder
{
    public const int DefaultCapacity = 10_000;

    private readonly Channel<GatewayUsage> _channel;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<GatewayUsageChannel> _logger;
    private long _dropped;

    public GatewayUsageChannel(TimeProvider timeProvider, ILogger<GatewayUsageChannel> logger)
        : this(timeProvider, logger, DefaultCapacity)
    {
    }

    internal GatewayUsageChannel(TimeProvider timeProvider, ILogger<GatewayUsageChannel> logger, int capacity)
    {
        _timeProvider = timeProvider;
        _logger = logger;
        _channel = Channel.CreateBounded<GatewayUsage>(
            new BoundedChannelOptions(capacity) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true },
            OnDropped);
    }

    /// <summary>The background writer's end of the queue.</summary>
    public ChannelReader<GatewayUsage> Reader => _channel.Reader;

    public void RecordAttempt(GatewayConfiguration gateway, string modelId, TokenUsage tokens, bool served)
    {
        if (GatewayUsage.OfAttempt(_timeProvider.GetUtcNow(), gateway, modelId, tokens, served) is { } usage)
            _channel.Writer.TryWrite(usage);
    }

    // First drop and every thousandth one after it: a stalled writer must not flood the log.
    private void OnDropped(GatewayUsage dropped)
    {
        var count = Interlocked.Increment(ref _dropped);
        if (count == 1 || count % 1000 == 0)
            _logger.LogWarning("Token usage queue is full; dropped the oldest usage ({DroppedCount} dropped so far)", count);
    }
}
