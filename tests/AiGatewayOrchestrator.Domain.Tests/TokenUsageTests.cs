using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Xunit;

namespace AiGatewayOrchestrator.Domain.Tests;

public sealed class TokenUsageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 22, 30, 0, TimeSpan.FromHours(-3));

    private static GatewayConfiguration CreateConfig() =>
        GatewayConfiguration.Create("Primary", "openai", Priority.From(1), "gpt-4o", EffortLevel.Medium, false, new Dictionary<string, string>());

    [Fact]
    public void Max_KeepsTheLargerValuePerCountAndUnknownOnlyWhenBothAre() =>
        Assert.Equal(
            new TokenUsage(5, 7, null, 9),
            new TokenUsage(5, 0, null, 1).Max(new TokenUsage(0, 7, null, 9)));

    [Fact]
    public void Plus_AddsPerCountAndUnknownOnlyWhenBothAre() =>
        Assert.Equal(
            new TokenUsage(5, 7, null, 10),
            new TokenUsage(5, null, null, 1).Plus(new TokenUsage(0, 7, null, 9)));

    [Fact]
    public void Plus_NeverOverflows() =>
        Assert.Equal(int.MaxValue, new TokenUsage(int.MaxValue, null, null, null).Plus(new TokenUsage(1, null, null, null)).InputTokens);

    [Fact]
    public void OfAttempt_CountsForTheUtcDay()
    {
        var gateway = CreateConfig();

        var usage = GatewayUsage.OfAttempt(Now, gateway, "gpt-4o", new TokenUsage(1, null, 3, 4), served: true)!;

        Assert.Equal(new DateOnly(2026, 12, 26), usage.Day);
        Assert.Equal((gateway.Id, "Primary", "gpt-4o"), (usage.GatewayId, usage.GatewayName, usage.ModelId));
        Assert.Equal((1L, 1L, 0L, 3L, 4L), (usage.Requests, usage.InputTokens, usage.CacheReadTokens, usage.CacheWriteTokens, usage.OutputTokens));
    }

    [Fact]
    public void OfAttempt_NotServed_CountsTokensOnly()
    {
        Assert.Equal(0, GatewayUsage.OfAttempt(Now, CreateConfig(), "m", new TokenUsage(1, null, null, null), served: false)!.Requests);
        Assert.Null(GatewayUsage.OfAttempt(Now, CreateConfig(), "m", TokenUsage.None, served: false));
        Assert.Equal(1, GatewayUsage.OfAttempt(Now, CreateConfig(), "m", TokenUsage.None, served: true)!.Requests);
    }

    [Theory]
    [InlineData(1, "2026-12-26")]
    [InlineData(7, "2026-12-20")]
    [InlineData(90, "2026-09-28")]
    public void UsagePeriod_EndsTodayInUtcInclusive(int days, string from)
    {
        var period = UsagePeriod.Last(days, Now);

        Assert.Equal((days, DateOnly.Parse(from), new DateOnly(2026, 12, 26)), (period.Days, period.From, period.To));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(91)]
    public void UsagePeriod_OutOfRange_Throws(int days) =>
        Assert.Contains(days.ToString(), Assert.Throws<InvalidUsagePeriodException>(() => UsagePeriod.Last(days, Now)).Message);
}
