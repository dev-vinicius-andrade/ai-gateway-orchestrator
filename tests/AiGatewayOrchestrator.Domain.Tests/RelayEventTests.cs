using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Records;
using Xunit;

namespace AiGatewayOrchestrator.Domain.Tests;

public sealed class RelayEventTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 10, 12, 0, 0, TimeSpan.FromHours(2));

    [Fact]
    public void Create_StoresUtcTime_AndATimeOrderedId()
    {
        var first = RelayEvent.Create("session", Guid.NewGuid(), At, "request-started");
        var later = RelayEvent.Create("session", Guid.NewGuid(), At.AddSeconds(1), "request-completed");

        Assert.Equal(TimeSpan.Zero, first.OccurredAt.Offset);
        Assert.Equal(At, first.OccurredAt);
        Assert.Equal(7, first.Id.Version);
        Assert.True(first.Id.CompareTo(later.Id) < 0);
    }

    [Fact]
    public void Create_CutsTextFieldsToTheirColumnLengths()
    {
        var relayEvent = RelayEvent.Create(
            new string('s', 300), Guid.NewGuid(), At, "attempt-failed",
            detail: new string('d', 900), promptPreview: new string('p', 400), gatewayName: new string('g', 400));

        Assert.Equal(RelayEvent.MaxSessionKeyLength, relayEvent.SessionKey.Length);
        Assert.Equal(RelayEvent.MaxDetailLength, relayEvent.Detail!.Length);
        Assert.Equal(RelayEvent.MaxPromptPreviewLength, relayEvent.PromptPreview!.Length);
        Assert.Equal(256, relayEvent.GatewayName!.Length);
    }

    [Fact]
    public void Create_RequiresSessionKeyAndKind()
    {
        Assert.Throws<ArgumentException>(() => RelayEvent.Create(" ", Guid.NewGuid(), At, "request-started"));
        Assert.Throws<ArgumentException>(() => RelayEvent.Create("session", Guid.NewGuid(), At, ""));
    }

    [Fact]
    public void AllDown_NamesWhenTheNextGatewayIsBack()
    {
        var exception = NoGatewaysConfiguredException.AllDown(2, new DateTimeOffset(2026, 12, 10, 14, 5, 0, TimeSpan.Zero));

        Assert.Equal(
            "No gateway available: all 2 active gateways are marked down after repeated failures; the next one is back at 14:05:00 UTC.",
            exception.Message);
    }
}
