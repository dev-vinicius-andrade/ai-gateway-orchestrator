using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Xunit;

namespace AiGatewayOrchestrator.Domain.Tests;

public sealed class RoutingHistoryTests
{
    private static GatewayConfiguration CreateConfig() =>
        GatewayConfiguration.Create("Primary", "openai", Priority.From(1), "gpt-4o", EffortLevel.Medium, false, new Dictionary<string, string>());

    [Theory]
    [InlineData(1)]
    [InlineData(50)]
    [InlineData(200)]
    public void RoutingHistoryLimit_InRange_Accepted(int value) =>
        Assert.Equal(value, RoutingHistoryLimit.From(value).Value);

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(201)]
    public void RoutingHistoryLimit_OutOfRange_Throws(int value)
    {
        var ex = Assert.Throws<InvalidRoutingHistoryLimitException>(() => RoutingHistoryLimit.From(value));

        Assert.Contains(value.ToString(), ex.Message);
    }

    [Fact]
    public void RoutingHistoryLimit_Default_Is50() =>
        Assert.Equal(50, RoutingHistoryLimit.Default.Value);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(499, 499)]
    [InlineData(500, 500)]
    [InlineData(501, 500)]
    [InlineData(5000, 500)]
    public void RoutingAttemptFailure_TruncatesMessageTo500(int length, int expected)
    {
        var attempt = RoutingAttempt.Failure(1, CreateConfig(), new string('m', length));

        Assert.Equal(expected, attempt.FailureMessage!.Length);
        Assert.False(attempt.Succeeded);
    }

    [Fact]
    public void RoutingAttempt_SnapshotsConfigurationNameAndType()
    {
        var config = CreateConfig();

        var attempt = RoutingAttempt.Success(3, config);

        Assert.Equal(new RoutingAttempt(3, config.Id, "Primary", "openai", true, null), attempt);
    }

    [Fact]
    public void RoutingHistoryEntryServed_CarriesServingGatewayAndResponseMetadata()
    {
        var config = CreateConfig();
        var occurredAt = new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.FromHours(-3));

        var entry = RoutingHistoryEntry.Served(
            occurredAt,
            TimeSpan.FromMilliseconds(1234.7),
            [RoutingAttempt.Success(1, config)],
            config,
            new GatewayResponse("content", "gpt-4o", 9));

        Assert.Equal(RoutingOutcome.Succeeded, entry.Outcome);
        Assert.Equal(config.Id, entry.ServedByGatewayId);
        Assert.Equal("Primary", entry.ServedByGatewayName);
        Assert.Equal("gpt-4o", entry.ModelUsed);
        Assert.Equal(9, entry.TokensUsed);
        Assert.Equal(1234, entry.DurationMs);
        Assert.Equal(TimeSpan.Zero, entry.OccurredAt.Offset);
        Assert.Equal(occurredAt, entry.OccurredAt);
    }

    [Fact]
    public void RoutingHistoryEntryFailed_HasNoServingGatewayAndNonNegativeDuration()
    {
        var entry = RoutingHistoryEntry.Failed(DateTimeOffset.UtcNow, TimeSpan.FromMilliseconds(-5), [RoutingAttempt.Failure(1, CreateConfig(), "down")]);

        Assert.Equal(RoutingOutcome.Failed, entry.Outcome);
        Assert.Null(entry.ServedByGatewayId);
        Assert.Null(entry.ServedByGatewayName);
        Assert.Null(entry.ModelUsed);
        Assert.Null(entry.TokensUsed);
        Assert.Equal(0, entry.DurationMs);
    }
}
