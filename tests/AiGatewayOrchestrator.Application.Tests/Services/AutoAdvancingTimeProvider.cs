namespace AiGatewayOrchestrator.Application.Tests.Services;

/// <summary>
/// A clock whose timers fire at once: each timer moves the clock forward by its due time and
/// then fires (on the thread pool), so <c>Task.Delay(wait, timeProvider)</c> completes instantly
/// while the clock shows the wait passed. Every due time is recorded in <see cref="Waits"/>.
/// </summary>
internal sealed class AutoAdvancingTimeProvider(DateTimeOffset start) : TimeProvider
{
    private readonly Lock _gate = new();
    private readonly List<TimeSpan> _waits = [];
    private DateTimeOffset _now = start;

    public IReadOnlyList<TimeSpan> Waits
    {
        get
        {
            using var scope = _gate.EnterScope();
            return [.. _waits];
        }
    }

    public TimeSpan TotalWaited => Waits.Aggregate(TimeSpan.Zero, (total, wait) => total + wait);

    /// <summary>Runs after each timer advanced the clock, before it fires (e.g. to cancel the caller).</summary>
    public Action<TimeSpan>? OnWait { get; set; }

    public override DateTimeOffset GetUtcNow()
    {
        using var scope = _gate.EnterScope();
        return _now;
    }

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => GetUtcNow().UtcTicks;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        if (dueTime == Timeout.InfiniteTimeSpan)
            return new InertTimer();

        Advance(dueTime);
        OnWait?.Invoke(dueTime);
        ThreadPool.QueueUserWorkItem(_ => callback(state));
        return new InertTimer();
    }

    private void Advance(TimeSpan dueTime)
    {
        using var scope = _gate.EnterScope();
        _waits.Add(dueTime);
        _now += dueTime;
    }

    private sealed class InertTimer : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
