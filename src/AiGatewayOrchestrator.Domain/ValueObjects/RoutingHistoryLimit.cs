using AiGatewayOrchestrator.Domain.Exceptions;

namespace AiGatewayOrchestrator.Domain.ValueObjects;

/// <summary>How many routing history entries one read returns: 1 to <see cref="MaxValue"/>.</summary>
public readonly record struct RoutingHistoryLimit
{
    public const int DefaultValue = 50;
    public const int MinValue = 1;
    public const int MaxValue = 200;

    public int Value { get; }

    private RoutingHistoryLimit(int value) => Value = value;

    public static RoutingHistoryLimit Default { get; } = new(DefaultValue);

    public static RoutingHistoryLimit From(int value)
    {
        if (value is < MinValue or > MaxValue)
            throw new InvalidRoutingHistoryLimitException(value, MinValue, MaxValue);

        return new RoutingHistoryLimit(value);
    }

    public override string ToString() => Value.ToString();
}
