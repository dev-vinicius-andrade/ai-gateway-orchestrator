using System.Net;
using System.Text;
using System.Text.Json;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

/// <summary>The session timeline endpoints: <c>/api/sessions</c>, <c>/api/sessions/{key}/events</c>, <c>/api/events/recent</c>.</summary>
public sealed class SessionsEndpointTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static readonly string[] EventProperties =
        ["id", "sessionKey", "requestId", "occurredAt", "kind", "gatewayId", "gatewayName", "detail", "model", "inputTokens", "outputTokens", "promptPreview"];

    private static readonly string[] SessionProperties =
        ["sessionKey", "firstSeenAt", "lastActivityAt", "requests", "failedRequests", "switches", "takeovers", "lastGatewayName", "lastPromptPreview"];

    private static RelayEvent Event(string session, int seconds, string kind, string? gateway = null, string? preview = null) =>
        RelayEvent.Create(session, Guid.NewGuid(), Start.AddSeconds(seconds), kind, gatewayName: gateway, promptPreview: preview, detail: kind);

    private static GatewayApiFactory FactoryWithTimeline()
    {
        var factory = new GatewayApiFactory();
        factory.Events.Add(
            Event("s1", 0, RelayEventKinds.RequestStarted, preview: "fix the build"),
            Event("s1", 1, RelayEventKinds.AttemptFailed, "Primary"),
            Event("s1", 2, RelayEventKinds.GatewaySwitched, "Backup"),
            Event("s1", 3, RelayEventKinds.RequestCompleted, "Backup"),
            Event("s2", 10, RelayEventKinds.RequestStarted),
            Event("s2", 11, RelayEventKinds.RequestFailed));
        return factory;
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"expected {(int)expected}, got {(int)response.StatusCode}: {raw}");
        return JsonDocument.Parse(raw).RootElement.Clone();
    }

    private static IEnumerable<string> Names(JsonElement element) => element.EnumerateObject().Select(property => property.Name);

    [Fact]
    public async Task Sessions_ListsEverySessionNewestActivityFirst_WithTheContractFields()
    {
        using var factory = FactoryWithTimeline();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync("/api/sessions");

        var sessions = await ReadJsonAsync(response);
        Assert.Equal(["s2", "s1"], sessions.EnumerateArray().Select(session => session.GetProperty("sessionKey").GetString()));
        var s1 = sessions[1];
        Assert.Equal(SessionProperties, Names(s1));
        Assert.Equal(1, s1.GetProperty("requests").GetInt32());
        Assert.Equal(1, s1.GetProperty("switches").GetInt32());
        Assert.Equal("Backup", s1.GetProperty("lastGatewayName").GetString());
        Assert.Equal("fix the build", s1.GetProperty("lastPromptPreview").GetString());
        Assert.Equal(1, sessions[0].GetProperty("failedRequests").GetInt32());
    }

    [Fact]
    public async Task SessionEvents_AreOldestFirst_CarryTheSessionKey_AndHonourAfter()
    {
        using var factory = FactoryWithTimeline();
        using var client = factory.CreateAuthenticatedClient();

        using var all = await client.GetAsync("/api/sessions/s1/events");
        using var newer = await client.GetAsync($"/api/sessions/s1/events?after={Uri.EscapeDataString(Start.AddSeconds(1).ToString("O"))}&limit=1");

        var events = await ReadJsonAsync(all);
        Assert.Equal(
            [RelayEventKinds.RequestStarted, RelayEventKinds.AttemptFailed, RelayEventKinds.GatewaySwitched, RelayEventKinds.RequestCompleted],
            events.EnumerateArray().Select(relayEvent => relayEvent.GetProperty("kind").GetString()));
        Assert.Equal(EventProperties, Names(events[0]));
        Assert.All(events.EnumerateArray(), relayEvent => Assert.Equal("s1", relayEvent.GetProperty("sessionKey").GetString()));
        var page = await ReadJsonAsync(newer);
        Assert.Equal(RelayEventKinds.GatewaySwitched, Assert.Single(page.EnumerateArray()).GetProperty("kind").GetString());
    }

    [Fact]
    public async Task RecentEvents_AreNewestFirstAcrossSessions_EachWithItsSessionKey()
    {
        using var factory = FactoryWithTimeline();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync("/api/events/recent?limit=3");

        var events = await ReadJsonAsync(response);
        Assert.Equal(
            [("s2", RelayEventKinds.RequestFailed), ("s2", RelayEventKinds.RequestStarted), ("s1", RelayEventKinds.RequestCompleted)],
            events.EnumerateArray().Select(relayEvent => (relayEvent.GetProperty("sessionKey").GetString(), relayEvent.GetProperty("kind").GetString())));
    }

    [Theory]
    [InlineData("/api/sessions?limit=0")]
    [InlineData("/api/sessions/s1/events?limit=1001")]
    [InlineData("/api/events/recent?limit=501")]
    public async Task LimitOutOfRange_Returns400(string url)
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/sessions")]
    [InlineData("/api/sessions/s1/events")]
    [InlineData("/api/events/recent")]
    public async Task WithoutCredentials_Returns401(string url)
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task RelayedCall_EndsUpOnItsSessionTimeline()
    {
        var gateway = GatewayConfiguration.Create(
            "Primary", "anthropic-subscription", Priority.From(1), "claude-opus-5-5", EffortLevel.High, false,
            new Dictionary<string, string> { ["oauthAccessToken"] = "oauth-timeline-secret" });
        var handler = new FakeAnthropicHandler();
        handler.RespondTo("oauth-timeline-secret", () => FakeAnthropicHandler.Json(
            HttpStatusCode.OK,
            """{"id":"msg_1","type":"message","role":"assistant","content":[{"type":"text","text":"hi"}],"stop_reason":"end_turn","usage":{"input_tokens":4,"output_tokens":2}}"""));
        using var factory = new GatewayApiFactory { UpstreamHandler = handler };
        factory.UseConfigurations(gateway);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation("x-api-key", GatewayApiFactory.TestApiKey);
        client.DefaultRequestHeaders.TryAddWithoutValidation("x-claude-code-session-id", "cc-session-42");

        using var reply = await client.PostAsync(
            "/v1/messages",
            new StringContent("""{"model":"x","max_tokens":5,"messages":[{"role":"user","content":"say hi"}]}""", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, reply.StatusCode);

        var completed = await factory.Events.WaitForAsync(relayEvent => relayEvent.Kind == RelayEventKinds.RequestCompleted);
        Assert.Equal("cc-session-42", completed.SessionKey);
        Assert.Equal((4, 2), (completed.InputTokens, completed.OutputTokens));
        var started = factory.Events.Events.Single(relayEvent => relayEvent.Kind == RelayEventKinds.RequestStarted);
        Assert.Equal("say hi", started.PromptPreview);
        Assert.DoesNotContain(factory.Logs.Entries, entry => entry.Message.Contains("say hi", StringComparison.Ordinal));
        Assert.DoesNotContain(handler.Requests.Single().Body.ToJsonString(), "cc-session-42");
    }
}
