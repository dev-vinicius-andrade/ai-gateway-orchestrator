using AiGatewayOrchestrator.Application.Exceptions;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Application.Services.Relay;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services.Relay;

public sealed class MessagesStreamTakeoverTests
{
    private static List<ServerSentEvent> Feed(MessagesStreamTakeover takeover, params ServerSentEvent[] events) =>
        [.. events.SelectMany(takeover.Accept)];

    private static MessagesStreamTakeover StartedTakeover()
    {
        var takeover = new MessagesStreamTakeover();
        takeover.BeginAttempt();
        return takeover;
    }

    [Fact]
    public void MessageDelta_IsHeldUntilMessageStop()
    {
        var takeover = StartedTakeover();

        var beforeStop = Feed(takeover, Sse.MessageStart(), Sse.MessageDelta("end_turn", 4));

        Assert.Equal(["message_start"], beforeStop.Select(sseEvent => sseEvent.Event));
        Assert.True(takeover.MessageDeltaReceived);
        Assert.False(takeover.Completed);
        Assert.Equal(["message_delta", "message_stop"], Feed(takeover, Sse.MessageStop()).Select(sseEvent => sseEvent.Event));
        Assert.True(takeover.Completed);
    }

    [Fact]
    public void FinishAfterMessageDelta_ClosesOpenTextThenEmitsHeldDeltaAndSynthesizedStop()
    {
        var takeover = StartedTakeover();
        Feed(takeover, Sse.MessageStart(), Sse.TextStart(0), Sse.TextDelta(0, "All said"), Sse.MessageDelta("end_turn", 4));

        var finish = takeover.FinishAfterMessageDelta();

        Assert.Equal(["content_block_stop", "message_delta", "message_stop"], finish.Select(sseEvent => sseEvent.Event));
        Assert.Equal(0, RecordingSink.Data(finish[0])["index"]!.GetValue<int>());
        Assert.Equal("end_turn", (string?)RecordingSink.Data(finish[1])["delta"]!["stop_reason"]);
        Assert.Equal("message_stop", (string?)RecordingSink.Data(finish[2])["type"]);
        Assert.True(takeover.Completed);
        Assert.Equal(4, takeover.OutputTokens);
    }

    [Fact]
    public void FinishAfterMessageDelta_WithoutMessageDelta_Throws()
    {
        var takeover = StartedTakeover();
        Feed(takeover, Sse.MessageStart());

        Assert.False(takeover.MessageDeltaReceived);
        Assert.Throws<InvalidOperationException>(() => takeover.FinishAfterMessageDelta());
    }

    [Fact]
    public void BeginAttempt_ForgetsThePreviousGatewaysMessageDelta()
    {
        var takeover = StartedTakeover();
        Feed(takeover, Sse.MessageStart(), Sse.MessageDelta("end_turn", 4));

        takeover.BeginAttempt();

        Assert.False(takeover.MessageDeltaReceived);
    }

    [Fact]
    public void ContentBeforeMessageStart_IsAnInterruption()
    {
        var takeover = StartedTakeover();

        Assert.Throws<UpstreamStreamInterruptedException>(() => takeover.Accept(Sse.TextStart(0)));
        Assert.False(takeover.Committed);
    }

    [Fact]
    public void SecondMessageStart_IsSkippedAndBlocksAreBufferedUntilStop()
    {
        var takeover = StartedTakeover();
        Feed(takeover, Sse.MessageStart("msg_1"));
        takeover.BeginAttempt();

        var events = Feed(takeover, Sse.MessageStart("msg_2"), Sse.ToolUseStart(4, "toolu_1"), Sse.InputJsonDelta(4, "{}"));

        Assert.Empty(events);
        Assert.Equal(
            ["content_block_start", "content_block_delta", "content_block_stop"],
            Feed(takeover, Sse.BlockStop(4)).Select(sseEvent => sseEvent.Event));
        Assert.True(takeover.ToolUseDelivered);
    }
}
