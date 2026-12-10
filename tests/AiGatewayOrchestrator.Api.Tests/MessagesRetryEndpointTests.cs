using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

/// <summary>The relay's retry rounds through the real pipeline, with millisecond delays.</summary>
public sealed class MessagesRetryEndpointTests
{
    private const string PrimaryToken = "oauth-retry-primary";
    private const string BackupToken = "oauth-retry-backup";
    private const string Overloaded = """{"type":"error","error":{"type":"overloaded_error","message":"Overloaded"}}""";

    private static readonly GatewayConfiguration Primary = Gateway("Primary", 1, PrimaryToken);
    private static readonly GatewayConfiguration Backup = Gateway("Backup", 2, BackupToken);

    private static GatewayConfiguration Gateway(string name, int priority, string token) =>
        GatewayConfiguration.Create(
            name, "anthropic-subscription", Priority.From(priority), "claude-opus-5-5", EffortLevel.High, false,
            new Dictionary<string, string> { ["oauthAccessToken"] = token });

    private static GatewayApiFactory CreateFactory(FakeAnthropicHandler handler, Dictionary<string, string> settings)
    {
        settings["MessagesRelay:RetryDelays"] = "00:00:00.020,00:00:00.050";
        var factory = new GatewayApiFactory(settings: settings) { UpstreamHandler = handler };
        factory.UseConfigurations(Primary, Backup);
        return factory;
    }

    private static HttpClient Client(GatewayApiFactory factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation("x-api-key", GatewayApiFactory.TestApiKey);
        return client;
    }

    private static StringContent Body(bool stream) =>
        new($$"""{"model":"x","max_tokens":5,"stream":{{(stream ? "true" : "false")}},"messages":[{"role":"user","content":"hi"}]}""", Encoding.UTF8, "application/json");

    private static Func<HttpResponseMessage> FailsThen(int failures, Func<HttpResponseMessage> success)
    {
        var calls = 0;
        return () => Interlocked.Increment(ref calls) <= failures ? FakeAnthropicHandler.Json((HttpStatusCode)529, Overloaded) : success();
    }

    private static string Event(string name, string data) => $"event: {name}\ndata: {data}\n\n";

    [Fact]
    public async Task Stream_EveryGatewayFailsTwice_ClientGetsPingsThenTheWholeMessage()
    {
        var handler = new FakeAnthropicHandler();
        handler.RespondTo(PrimaryToken, FailsThen(2, () => FakeAnthropicHandler.Stream(
            Event("message_start", """{"type":"message_start","message":{"id":"msg_1","type":"message","role":"assistant","content":[],"model":"claude-opus-5-5","usage":{"input_tokens":3,"output_tokens":1}}}""") +
            Event("content_block_start", """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""") +
            Event("content_block_delta", """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Hello"}}""") +
            Event("content_block_stop", """{"type":"content_block_stop","index":0}""") +
            Event("message_delta", """{"type":"message_delta","delta":{"stop_reason":"end_turn","stop_sequence":null},"usage":{"output_tokens":2}}""") +
            Event("message_stop", """{"type":"message_stop"}"""))));
        handler.RespondTo(BackupToken, () => FakeAnthropicHandler.Json((HttpStatusCode)529, Overloaded));
        using var factory = CreateFactory(handler, []);
        using var client = Client(factory);

        using var response = await client.PostAsync("/v1/messages", Body(stream: true));
        var wire = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith("event: ping\ndata: {\"type\":\"ping\"}\n\n", wire);
        Assert.Contains("\"text\":\"Hello\"", wire);
        Assert.EndsWith(Event("message_stop", """{"type":"message_stop"}"""), wire);
        Assert.Equal(3, handler.RequestsWith(PrimaryToken).Count());
    }

    [Fact]
    public async Task NonStream_RetryBudgetSpent_Returns529Overloaded()
    {
        var handler = new FakeAnthropicHandler();
        handler.RespondTo(PrimaryToken, () => FakeAnthropicHandler.Json((HttpStatusCode)529, Overloaded));
        handler.RespondTo(BackupToken, () => FakeAnthropicHandler.Json(HttpStatusCode.ServiceUnavailable, Overloaded));
        using var factory = CreateFactory(handler, new Dictionary<string, string> { ["MessagesRelay:NonStreamMaxRetryDuration"] = "00:00:00.500" });
        using var client = Client(factory);

        using var response = await client.PostAsync("/v1/messages", Body(stream: false));

        Assert.Equal((HttpStatusCode)529, response.StatusCode);
        var error = JsonNode.Parse(await response.Content.ReadAsStringAsync())!["error"]!;
        Assert.Equal("overloaded_error", (string?)error["type"]);
        Assert.StartsWith("Gave up after retrying for 00:00:00.5000000.", (string?)error["message"]);
    }

    [Theory]
    [InlineData("MessagesRelay:RetryDelays", "00:00:02,soon")]
    [InlineData("MessagesRelay:RetryDelays", "00:00:00")]
    [InlineData("MessagesRelay:StreamMaxRetryDuration", "-00:00:01")]
    [InlineData("Gateways:Health:Cooldowns", "")]
    [InlineData("Gateways:Health:FailureThreshold", "0")]
    [InlineData("Sessions:RetentionDays", "0")]
    public void InvalidResilienceSetting_StopsStartup(string key, string value)
    {
        using var factory = new GatewayApiFactory(settings: new Dictionary<string, string> { [key] = value });

        Assert.ThrowsAny<Exception>(() => factory.CreateClient());
    }
}
