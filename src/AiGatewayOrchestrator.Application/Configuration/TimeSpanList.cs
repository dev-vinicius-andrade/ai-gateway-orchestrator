using System.Globalization;

namespace AiGatewayOrchestrator.Application.Configuration;

/// <summary>Parses comma-separated <see cref="TimeSpan"/> settings such as <c>"00:00:02,00:00:05"</c> (invariant format, spaces ignored).</summary>
internal static class TimeSpanList
{
    /// <summary>The values in order; empty for a blank setting; null when any entry is not a positive time span.</summary>
    public static IReadOnlyList<TimeSpan>? ParsePositive(string? text)
    {
        var entries = (text ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var values = entries.Select(ParseOrNull).ToList();

        return values.TrueForAll(value => value is { } span && span > TimeSpan.Zero)
            ? values.Select(value => value!.Value).ToList()
            : null;
    }

    private static TimeSpan? ParseOrNull(string entry) =>
        TimeSpan.TryParse(entry, CultureInfo.InvariantCulture, out var value) ? value : null;
}
