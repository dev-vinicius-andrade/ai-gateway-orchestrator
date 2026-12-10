using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Application.Services.Relay;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services.Relay;

public sealed class ClaudeCodeSessionTests
{
    private const string Session = "aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee";

    private static MessagesRelayRequest Request(string? userId, string? header = null)
    {
        var body = new JsonObject { ["model"] = "m", ["messages"] = new JsonArray() };
        if (userId is not null)
            body["metadata"] = new JsonObject { ["user_id"] = userId };

        return new MessagesRelayRequest(body, new AnthropicClientHeaders(null, [])) { ClientSessionId = header };
    }

    [Theory]
    [InlineData($"user_0123abcd_account_5678efgh_session_{Session}")]
    [InlineData($$"""{"device_id":"d","account_uuid":"a","session_id":"{{Session}}"}""")]
    [InlineData("user_x_account_y_session_AAAAAAAA-BBBB-4CCC-8DDD-EEEEEEEEEEEE")]
    public void ResolveKey_FindsTheSessionInMetadataUserId(string userId) =>
        Assert.Equal(Session, ClaudeCodeSession.ResolveKey(Request(userId)));

    [Fact]
    public void ResolveKey_PrefersTheHeader() =>
        Assert.Equal("from-header", ClaudeCodeSession.ResolveKey(Request($"user_session_{Session}", header: " from-header ")));

    [Theory]
    [InlineData(null)]
    [InlineData("user_without_a_session")]
    public void ResolveKey_FallsBackToUnknown(string? userId) =>
        Assert.Equal(SessionKeys.Unknown, ClaudeCodeSession.ResolveKey(Request(userId)));

    [Fact]
    public void WithUpstreamSession_ReplacesOnlyTheSessionId_InACopy()
    {
        var body = Request($"user_abc_account_def_session_{Session}").Body;
        var upstream = Guid.Parse("12345678-1234-8234-9234-123456789abc");

        var rewritten = ClaudeCodeSession.WithUpstreamSession(body, upstream);

        Assert.Equal("user_abc_account_def_session_12345678-1234-8234-9234-123456789abc", (string?)rewritten["metadata"]!["user_id"]);
        Assert.Equal($"user_abc_account_def_session_{Session}", (string?)body["metadata"]!["user_id"]);
    }

    [Fact]
    public void WithUpstreamSession_RewritesTheJsonForm()
    {
        var body = Request($$"""{"session_id":"{{Session}}","device_id":"d"}""").Body;
        var upstream = Guid.NewGuid();

        var rewritten = ClaudeCodeSession.WithUpstreamSession(body, upstream);

        Assert.Equal($$"""{"session_id":"{{upstream}}","device_id":"d"}""", (string?)rewritten["metadata"]!["user_id"]);
    }

    [Fact]
    public void WithUpstreamSession_WithoutASessionId_ReturnsTheBodyUnchanged()
    {
        var body = Request("user_plain").Body;

        Assert.Same(body, ClaudeCodeSession.WithUpstreamSession(body, Guid.NewGuid()));
    }

    [Fact]
    public void UpstreamSessionId_IsStablePerSessionGatewayAndGeneration()
    {
        var gateway = Guid.NewGuid();

        var id = ClaudeCodeSession.UpstreamSessionId(Session, gateway, 1);

        Assert.Equal(id, ClaudeCodeSession.UpstreamSessionId(Session, gateway, 1));
        Assert.NotEqual(id, ClaudeCodeSession.UpstreamSessionId(Session, gateway, 2));
        Assert.NotEqual(id, ClaudeCodeSession.UpstreamSessionId(Session, Guid.NewGuid(), 1));
        Assert.NotEqual(id, ClaudeCodeSession.UpstreamSessionId("other-session", gateway, 1));
        Assert.Equal(8, id.Version);
    }
}
