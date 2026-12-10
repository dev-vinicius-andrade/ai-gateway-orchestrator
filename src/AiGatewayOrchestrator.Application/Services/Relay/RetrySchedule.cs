namespace AiGatewayOrchestrator.Application.Services.Relay;

/// <summary>
/// The waits between relay rounds: the first delay after round 1, the second after round 2, ...,
/// the last one repeats forever. No delays means no retry loop (one round only).
/// </summary>
internal sealed class RetrySchedule(IReadOnlyList<TimeSpan> delays)
{
    public bool Enabled => delays.Count > 0;

    /// <summary>The wait after failed round <paramref name="failedRound"/> (1-based). Only valid when <see cref="Enabled"/>.</summary>
    public TimeSpan DelayAfter(int failedRound) => delays[Math.Clamp(failedRound, 1, delays.Count) - 1];
}
