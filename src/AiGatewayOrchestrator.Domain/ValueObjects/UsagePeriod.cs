using AiGatewayOrchestrator.Domain.Exceptions;

namespace AiGatewayOrchestrator.Domain.ValueObjects;

/// <summary>The last 1 to <see cref="MaxDays"/> UTC calendar days, today included.</summary>
public sealed record UsagePeriod
{
    public const int DefaultDays = 7;
    public const int MinDays = 1;
    public const int MaxDays = 90;

    private UsagePeriod(int days, DateOnly from, DateOnly to) => (Days, From, To) = (days, from, to);

    public int Days { get; }

    /// <summary>First day, inclusive.</summary>
    public DateOnly From { get; }

    /// <summary>Last day (today), inclusive.</summary>
    public DateOnly To { get; }

    /// <exception cref="InvalidUsagePeriodException"><paramref name="days"/> is out of range.</exception>
    public static UsagePeriod Last(int days, DateTimeOffset now)
    {
        if (days is < MinDays or > MaxDays)
            throw new InvalidUsagePeriodException(days, MinDays, MaxDays);

        var today = DateOnly.FromDateTime(now.UtcDateTime);
        return new UsagePeriod(days, today.AddDays(1 - days), today);
    }
}
