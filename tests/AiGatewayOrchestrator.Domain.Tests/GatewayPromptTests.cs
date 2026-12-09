using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Records;
using Xunit;

namespace AiGatewayOrchestrator.Domain.Tests;

public sealed class GatewayPromptTests
{
    [Fact]
    public void FromConversation_ValidConversation_UsesLastUserMessageAsContent()
    {
        IReadOnlyList<ChatMessage> messages =
        [
            new("system", "be brief"),
            new("user", "first question"),
            new("assistant", "first answer"),
            new("user", "follow-up"),
        ];

        var prompt = GatewayPrompt.FromConversation(messages);

        Assert.Equal("follow-up", prompt.Content);
        Assert.Equal(messages, prompt.Messages);
        Assert.Null(prompt.Credentials);
        Assert.False(prompt.UltraMode);
    }

    [Fact]
    public void FromConversation_CopiesMessagesSoCallerChangesDoNotLeakIn()
    {
        var messages = new List<ChatMessage> { new("user", "hello") };

        var prompt = GatewayPrompt.FromConversation(messages);
        messages.Add(new ChatMessage("assistant", "late"));

        Assert.Single(prompt.Messages);
    }

    [Fact]
    public void FromConversation_Empty_Throws()
    {
        var ex = Assert.Throws<InvalidPromptException>(() => GatewayPrompt.FromConversation([]));

        Assert.Contains("At least one message", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void FromConversation_BlankRole_Throws(string role)
    {
        var ex = Assert.Throws<InvalidPromptException>(
            () => GatewayPrompt.FromConversation([new("user", "hi"), new(role, "text")]));

        Assert.Contains("index 1", ex.Message);
        Assert.Contains("blank role", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void FromConversation_BlankContent_Throws(string content)
    {
        var ex = Assert.Throws<InvalidPromptException>(
            () => GatewayPrompt.FromConversation([new("user", content)]));

        Assert.Contains("index 0", ex.Message);
        Assert.Contains("blank content", ex.Message);
    }

    [Theory]
    [InlineData("tool")]
    [InlineData("User")]
    public void FromConversation_RoleOutsideAllowedSet_Throws(string role)
    {
        var ex = Assert.Throws<InvalidPromptException>(
            () => GatewayPrompt.FromConversation([new(role, "text"), new("user", "hi")]));

        Assert.Contains($"'{role}'", ex.Message);
    }

    [Theory]
    [InlineData("assistant")]
    [InlineData("system")]
    public void FromConversation_LastMessageNotUser_Throws(string role)
    {
        var ex = Assert.Throws<InvalidPromptException>(
            () => GatewayPrompt.FromConversation([new("user", "hi"), new(role, "text")]));

        Assert.Contains("last message", ex.Message);
    }
}
