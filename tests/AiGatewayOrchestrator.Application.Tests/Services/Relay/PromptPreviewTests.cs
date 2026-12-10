using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Application.Services.Relay;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services.Relay;

public sealed class PromptPreviewTests
{
    private static JsonObject Body(string messages) =>
        JsonNode.Parse($$"""{ "model": "m", "messages": {{messages}} }""")!.AsObject();

    [Fact]
    public void LastUserText_IsTaken_WithWhitespaceCollapsed() =>
        Assert.Equal(
            "second question here",
            PromptPreview.From(Body("""[{"role":"user","content":"first"},{"role":"assistant","content":"x"},{"role":"user","content":"  second\n\tquestion   here "}]""")));

    [Fact]
    public void SystemReminderBlocks_AreSkipped() =>
        Assert.Equal(
            "real prompt",
            PromptPreview.From(Body("""[{"role":"user","content":[{"type":"text","text":"real prompt"},{"type":"text","text":"<system-reminder>noise</system-reminder>"}]}]""")));

    [Fact]
    public void ToolResultOnlyTurn_FallsBackToAnEarlierUserText() =>
        Assert.Equal(
            "run the tests",
            PromptPreview.From(Body("""[{"role":"user","content":"run the tests"},{"role":"assistant","content":"ok"},{"role":"user","content":[{"type":"tool_result","tool_use_id":"t","content":"passed"}]}]""")));

    [Fact]
    public void LongText_IsCutTo200Characters() =>
        Assert.Equal(200, PromptPreview.From(Body($$"""[{"role":"user","content":"{{new string('a', 500)}}"}]"""))!.Length);

    [Fact]
    public void NoUserText_GivesNull() =>
        Assert.Null(PromptPreview.From(Body("""[{"role":"assistant","content":"hello"}]""")));
}
