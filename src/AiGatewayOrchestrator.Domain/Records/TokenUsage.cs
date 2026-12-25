namespace AiGatewayOrchestrator.Domain.Records;

/// <summary>
/// Tokens a provider reported; null means it did not report that count. Input tokens never
/// include the cached ones: cache reads and cache writes are counted apart.
/// </summary>
public sealed record TokenUsage(int? InputTokens, int? CacheReadTokens, int? CacheWriteTokens, int? OutputTokens)
{
    /// <summary>Nothing was reported.</summary>
    public static TokenUsage None { get; } = new(null, null, null, null);

    /// <summary>True when at least one token was reported.</summary>
    public bool HasTokens => InputTokens > 0 || CacheReadTokens > 0 || CacheWriteTokens > 0 || OutputTokens > 0;

    /// <summary>The larger value of every count: two cumulative reports of the same attempt.</summary>
    public TokenUsage Max(TokenUsage other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Combine(other, Math.Max);
    }

    /// <summary>The sum of every count: two different attempts.</summary>
    public TokenUsage Plus(TokenUsage other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Combine(other, AddSaturating);
    }

    private TokenUsage Combine(TokenUsage other, Func<int, int, int> combine) =>
        new(
            CombineCount(InputTokens, other.InputTokens, combine),
            CombineCount(CacheReadTokens, other.CacheReadTokens, combine),
            CombineCount(CacheWriteTokens, other.CacheWriteTokens, combine),
            CombineCount(OutputTokens, other.OutputTokens, combine));

    private static int? CombineCount(int? first, int? second, Func<int, int, int> combine) =>
        (first, second) is ({ } left, { } right) ? combine(left, right) : first ?? second;

    // Counts come from third parties: an absurd one must not overflow into a negative total.
    private static int AddSaturating(int left, int right) => (int)Math.Min(int.MaxValue, (long)left + right);
}
