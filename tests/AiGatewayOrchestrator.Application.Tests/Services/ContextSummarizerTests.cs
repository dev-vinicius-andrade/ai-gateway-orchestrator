using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Domain.Records;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services;

public sealed class ContextSummarizerTests
{
    private readonly ContextSummarizer _summarizer = new();

    [Fact]
    public async Task SummarizeAsync_PrependsFailureNotice()
    {
        var messages = new List<ChatMessage>
        {
            new("user", "Hello"),
            new("assistant", "Hi there"),
        };

        var result = await _summarizer.SummarizeAsync(messages, "openai");

        Assert.Equal(3, result.Count);
        Assert.Equal("system", result[0].Role);
        Assert.Contains("openai", result[0].Content);
        Assert.Contains("failed", result[0].Content);
    }

    [Fact]
    public async Task SummarizeAsync_KeepsAllMessagesWhenUnderLimit()
    {
        var messages = new List<ChatMessage>
        {
            new("user", "msg1"),
            new("assistant", "msg2"),
        };

        var result = await _summarizer.SummarizeAsync(messages, "anthropic");

        // system message + 2 original messages
        Assert.Equal(3, result.Count);
        Assert.Equal("msg1", result[1].Content);
        Assert.Equal("msg2", result[2].Content);
    }

    [Fact]
    public async Task SummarizeAsync_TruncatesToLastThreeMessages()
    {
        var messages = new List<ChatMessage>
        {
            new("user", "old1"),
            new("assistant", "old2"),
            new("user", "old3"),
            new("assistant", "recent1"),
            new("user", "recent2"),
            new("assistant", "recent3"),
        };

        var result = await _summarizer.SummarizeAsync(messages, "gemini");

        // system message + last 3 messages
        Assert.Equal(4, result.Count);
        Assert.Equal("system", result[0].Role);
        Assert.Equal("recent1", result[1].Content);
        Assert.Equal("recent2", result[2].Content);
        Assert.Equal("recent3", result[3].Content);
    }

    [Fact]
    public async Task SummarizeAsync_IncludesFailedProviderTypeInNotice()
    {
        var messages = new List<ChatMessage> { new("user", "test") };

        var result = await _summarizer.SummarizeAsync(messages, "custom-provider");

        Assert.Contains("custom-provider", result[0].Content);
    }

    [Fact]
    public async Task SummarizeAsync_HandlesEmptyMessageList()
    {
        var messages = new List<ChatMessage>();

        var result = await _summarizer.SummarizeAsync(messages, "openai");

        Assert.Single(result);
        Assert.Equal("system", result[0].Role);
    }
}