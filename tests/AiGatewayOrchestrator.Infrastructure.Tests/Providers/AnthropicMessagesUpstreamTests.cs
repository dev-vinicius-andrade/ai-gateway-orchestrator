using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Application.Exceptions;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.ValueObjects;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using AiGatewayOrchestrator.Infrastructure.Providers;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Providers;

public sealed class AnthropicMessagesUpstreamTests
{
    private const string Token = "oauth-token-123";

    private readonly RecordingHandler _handler = new();

    private AnthropicMessagesUpstream CreateSut(string? baseUrl = null) =>
        new(
            new HttpClient(_handler) { Timeout = Timeout.InfiniteTimeSpan },
            Options.Create(baseUrl is null ? new AnthropicGatewayOptions() : new AnthropicGatewayOptions { BaseUrl = baseUrl }));

    private static GatewayConfiguration Gateway(IReadOnlyDictionary<string, string>? credentials = null) =>
        GatewayConfiguration.Create(
            "Primary",
            "anthropic-subscription",
            Priority.From(1),
            "claude-opus-5-5",
            EffortLevel.Max,
            ultraMode: false,
            credentials ?? new Dictionary<string, string> { ["oauthAccessToken"] = Token });

    private static JsonObject ClientBody(string extra = "") =>
        JsonNode.Parse($$"""
            {
              "model": "claude-client-choice",
              "max_tokens": 100,
              "stream": true,
              "metadata": { "user_id": "u-1" },
              "messages": [{ "role": "user", "content": "hi" }]{{extra}}
            }
            """)!.AsObject();

    private static UpstreamMessagesRequest Request(
        JsonObject? body = null,
        AnthropicClientHeaders? headers = null,
        AnthropicMessagesEndpoint endpoint = AnthropicMessagesEndpoint.Messages,
        bool stream = true,
        GatewayConfiguration? gateway = null) =>
        new(gateway ?? Gateway(), endpoint, body ?? ClientBody(), headers ?? AnthropicClientHeaders.None, stream);

    private static HttpResponseMessage Sse(string wire) =>
        new(HttpStatusCode.OK) { Content = new StringContent(wire, Encoding.UTF8, "text/event-stream") };

    [Fact]
    public async Task SendAsync_PostsToMessagesUnderDefaultBaseUrlWithBearerToken()
    {
        _handler.NextResponse = Sse("");

        using var _ = await CreateSut().SendAsync(Request());

        var request = _handler.Request!;
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.anthropic.com/v1/messages", request.RequestUri!.ToString());
        Assert.Equal($"Bearer {Token}", request.Headers.Authorization?.ToString());
        Assert.False(request.Headers.Contains("x-api-key"));
    }

    [Theory]
    [InlineData("http://fake-anthropic:9000", "http://fake-anthropic:9000/v1/messages/count_tokens")]
    [InlineData("http://fake-anthropic:9000/", "http://fake-anthropic:9000/v1/messages/count_tokens")]
    [InlineData("", "https://api.anthropic.com/v1/messages/count_tokens")]
    public async Task SendAsync_CountTokens_UsesConfiguredBaseUrl(string baseUrl, string expectedUrl)
    {
        _handler.NextResponse = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"input_tokens\":5}") };

        using var _ = await CreateSut(baseUrl).SendAsync(Request(endpoint: AnthropicMessagesEndpoint.CountTokens, stream: false));

        Assert.Equal(expectedUrl, _handler.Request!.RequestUri!.ToString());
    }

    [Fact]
    public async Task SendAsync_DefaultsAnthropicVersionAndAddsOAuthBeta()
    {
        _handler.NextResponse = Sse("");

        using var _ = await CreateSut().SendAsync(Request());

        Assert.Equal("2023-06-01", _handler.Request!.Headers.GetValues("anthropic-version").Single());
        Assert.Equal("oauth-2025-04-20", _handler.Request.Headers.GetValues("anthropic-beta").Single());
    }

    [Fact]
    public async Task SendAsync_ForwardsClientVersionAndMergesBetasWithoutDuplicates()
    {
        _handler.NextResponse = Sse("");
        var headers = new AnthropicClientHeaders("2024-01-01", ["claude-code-20250219, oauth-2025-04-20", "fine-grained-tool-streaming-2025-05-14"]);

        using var _ = await CreateSut().SendAsync(Request(headers: headers));

        Assert.Equal("2024-01-01", _handler.Request!.Headers.GetValues("anthropic-version").Single());
        Assert.Equal(
            "claude-code-20250219,oauth-2025-04-20,fine-grained-tool-streaming-2025-05-14",
            string.Join(",", _handler.Request.Headers.GetValues("anthropic-beta")));
    }

    private static GatewayConfiguration ApiKeyGateway(IReadOnlyDictionary<string, string>? credentials = null) =>
        GatewayConfiguration.Create(
            "Company key",
            "anthropic-api-key",
            Priority.From(2),
            "claude-opus-5-5",
            EffortLevel.High,
            ultraMode: false,
            credentials ?? new Dictionary<string, string> { ["apiKey"] = "sk-ant-api-test" });

    [Fact]
    public async Task SendAsync_ApiKeyGateway_SendsXApiKeyWithoutBearerOrOAuthBeta()
    {
        _handler.NextResponse = Sse("");
        var headers = new AnthropicClientHeaders(null, ["claude-code-20250219, oauth-2025-04-20"]);

        using var _ = await CreateSut().SendAsync(Request(headers: headers, gateway: ApiKeyGateway()));

        var request = _handler.Request!;
        Assert.Equal("sk-ant-api-test", request.Headers.GetValues("x-api-key").Single());
        Assert.Null(request.Headers.Authorization);
        Assert.Equal("claude-code-20250219", string.Join(",", request.Headers.GetValues("anthropic-beta")));
    }

    [Fact]
    public async Task SendAsync_ApiKeyGatewayWithoutClientBetas_SendsNoBetaHeader()
    {
        _handler.NextResponse = Sse("");

        using var _ = await CreateSut().SendAsync(Request(gateway: ApiKeyGateway()));

        Assert.False(_handler.Request!.Headers.Contains("anthropic-beta"));
    }

    [Fact]
    public async Task SendAsync_ApiKeyGatewayWithoutKey_ThrowsBeforeSending()
    {
        var gateway = ApiKeyGateway(new Dictionary<string, string> { ["oauthAccessToken"] = Token });

        var ex = await Assert.ThrowsAsync<ProviderRequestException>(() => CreateSut().SendAsync(Request(gateway: gateway)));

        Assert.Contains("'apiKey'", ex.Message);
        Assert.Null(_handler.Request);
    }

    [Fact]
    public async Task SendAsync_ApiKeyGatewayWithBaseUrl_RelaysThereWithKeyInBothHeaders()
    {
        _handler.NextResponse = Sse("");
        var gateway = ApiKeyGateway(new Dictionary<string, string> { ["apiKey"] = "sk-third-party", ["baseUrl"] = "https://ghostcli.example" });

        using var _ = await CreateSut("http://fake-anthropic:9000").SendAsync(Request(gateway: gateway));

        var request = _handler.Request!;
        Assert.Equal("https://ghostcli.example/v1/messages", request.RequestUri!.ToString());
        Assert.Equal("sk-third-party", request.Headers.GetValues("x-api-key").Single());
        Assert.Equal("Bearer sk-third-party", request.Headers.Authorization?.ToString());
    }

    [Fact]
    public async Task SendAsync_SubscriptionGatewayWithBaseUrl_IgnoresIt()
    {
        _handler.NextResponse = Sse("");
        var gateway = Gateway(new Dictionary<string, string> { ["oauthAccessToken"] = Token, ["baseUrl"] = "https://ghostcli.example" });

        using var _ = await CreateSut().SendAsync(Request(gateway: gateway));

        Assert.Equal("https://api.anthropic.com/v1/messages", _handler.Request!.RequestUri!.ToString());
        Assert.False(_handler.Request.Headers.Contains("x-api-key"));
    }

    [Fact]
    public async Task SendAsync_ApiKeyGatewayWithInvalidBaseUrl_ThrowsGatewayProviderExceptionWithoutRequest()
    {
        var gateway = ApiKeyGateway(new Dictionary<string, string> { ["apiKey"] = "sk-third-party", ["baseUrl"] = "not a url" });

        var ex = await Assert.ThrowsAnyAsync<GatewayProviderException>(() => CreateSut().SendAsync(Request(gateway: gateway)));

        Assert.Contains("'baseUrl'", ex.Message);
        Assert.Null(_handler.Request);
    }

    [Fact]
    public async Task SendAsync_ReplacesModelDefaultsEffortAndKeepsEveryOtherField()
    {
        _handler.NextResponse = Sse("");
        var body = ClientBody();

        using var _ = await CreateSut().SendAsync(Request(body));

        var sent = JsonNode.Parse(_handler.Body!)!;
        var expected = ClientBody();
        expected["model"] = "claude-opus-5-5";
        expected["output_config"] = new JsonObject { ["effort"] = "max" };
        Assert.True(JsonNode.DeepEquals(expected, sent), sent.ToJsonString());
        Assert.Equal("claude-client-choice", (string?)body["model"]);
    }

    [Fact]
    public async Task SendAsync_WithAnAttemptModel_SendsThatModelInsteadOfThePrimary()
    {
        _handler.NextResponse = Sse("");

        using var _ = await CreateSut().SendAsync(Request() with { ModelId = "claude-fallback-1" });

        Assert.Equal("claude-fallback-1", (string?)JsonNode.Parse(_handler.Body!)!["model"]);
    }

    [Fact]
    public async Task SendAsync_WithoutDefaultEffort_ReplacesOnlyTheModel()
    {
        _handler.NextResponse = Sse("");

        using var _ = await CreateSut().SendAsync(Request() with { ModelId = "claude-small", AddDefaultEffort = false });

        var expected = ClientBody();
        expected["model"] = "claude-small";
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(_handler.Body!)), _handler.Body);
    }

    [Fact]
    public async Task SendAsync_WithoutDefaultEffort_StillKeepsClientEffort()
    {
        _handler.NextResponse = Sse("");
        var body = ClientBody(""", "output_config": { "effort": "low" }""");

        using var _ = await CreateSut().SendAsync(Request(body) with { AddDefaultEffort = false });

        Assert.Equal("low", (string?)JsonNode.Parse(_handler.Body!)!["output_config"]!["effort"]);
    }

    [Fact]
    public async Task SendAsync_KeepsClientEffort()
    {
        _handler.NextResponse = Sse("");

        using var _ = await CreateSut().SendAsync(Request(ClientBody(""", "output_config": { "effort": "low", "format": "x" }""")));

        var outputConfig = JsonNode.Parse(_handler.Body!)!["output_config"]!;
        Assert.Equal("low", (string?)outputConfig["effort"]);
        Assert.Equal("x", (string?)outputConfig["format"]);
    }

    [Fact]
    public async Task SendAsync_CountTokens_ReplacesModelWithoutAddingEffort()
    {
        _handler.NextResponse = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") };

        using var _ = await CreateSut().SendAsync(Request(endpoint: AnthropicMessagesEndpoint.CountTokens, stream: false));

        var sent = JsonNode.Parse(_handler.Body!)!;
        Assert.Equal("claude-opus-5-5", (string?)sent["model"]);
        Assert.Null(sent["output_config"]);
    }

    [Fact]
    public async Task SendAsync_StreamingSuccess_ReturnsParsedEvents()
    {
        _handler.NextResponse = Sse("event: message_start\ndata: {\"type\":\"message_start\"}\n\nevent: message_stop\ndata: {\"type\":\"message_stop\"}\n\n");

        using var reply = await CreateSut().SendAsync(Request());

        Assert.Null(reply.Body);
        var events = new List<ServerSentEvent>();
        await foreach (var sseEvent in reply.Events!)
            events.Add(sseEvent);
        Assert.Equal(["message_start", "message_stop"], events.Select(sseEvent => sseEvent.Event));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData((HttpStatusCode)529)]
    public async Task SendAsync_ErrorStatus_ReturnsCompleteReplyVerbatim(HttpStatusCode status)
    {
        const string body = "{\"type\":\"error\",\"error\":{\"type\":\"x\",\"message\":\"y\"}}";
        _handler.NextResponse = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

        using var reply = await CreateSut().SendAsync(Request());

        Assert.Null(reply.Events);
        Assert.Equal((int)status, reply.StatusCode);
        Assert.Equal(body, reply.Body);
        Assert.StartsWith("application/json", reply.ContentType);
    }

    [Fact]
    public async Task SendAsync_NonStreamSuccess_ReturnsCompleteReply()
    {
        _handler.NextResponse = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"id\":\"msg_1\"}") };

        using var reply = await CreateSut().SendAsync(Request(stream: false));

        Assert.Equal(200, reply.StatusCode);
        Assert.Equal("{\"id\":\"msg_1\"}", reply.Body);
    }

    [Fact]
    public async Task SendAsync_MissingToken_ThrowsGatewayProviderExceptionWithoutRequest()
    {
        var gateway = Gateway(new Dictionary<string, string>());

        var exception = await Assert.ThrowsAnyAsync<GatewayProviderException>(() => CreateSut().SendAsync(Request(gateway: gateway)));

        Assert.Contains("oauthAccessToken", exception.Message);
        Assert.Null(_handler.Request);
    }

    [Fact]
    public async Task SendAsync_Unreachable_ThrowsGatewayProviderExceptionWithoutDetails()
    {
        _handler.Failure = new HttpRequestException("No such host: secret.internal");

        var exception = await Assert.ThrowsAnyAsync<GatewayProviderException>(() => CreateSut().SendAsync(Request()));

        Assert.DoesNotContain("secret.internal", exception.Message);
    }

    [Fact]
    public async Task SendAsync_StreamDroppedMidway_SurfacesAsStreamInterrupted()
    {
        _handler.NextResponse = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new AnthropicSseReaderTests.DroppingStream(Encoding.UTF8.GetBytes("event: ping\ndata: {}\n\n"))),
        };

        using var reply = await CreateSut().SendAsync(Request());

        await Assert.ThrowsAsync<UpstreamStreamInterruptedException>(async () =>
        {
            await foreach (var _ in reply.Events!)
            {
            }
        });
    }

    [Fact]
    public async Task SubscriptionProvider_UsesConfiguredBaseUrl()
    {
        _handler.NextResponse = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"content\":[{\"type\":\"text\",\"text\":\"hi\"}]}", Encoding.UTF8, "application/json"),
        };
        var provider = new AnthropicSubscriptionProvider(
            new HttpClient(_handler),
            Options.Create(new AnthropicGatewayOptions { BaseUrl = "http://fake-anthropic:9000" }));

        await provider.SendPromptAsync(new Domain.Records.GatewayPrompt(
            "p",
            [new Domain.Records.ChatMessage("user", "hi")],
            "claude-opus-5-5",
            EffortLevel.High,
            UltraMode: false,
            new Dictionary<string, string> { ["oauthAccessToken"] = Token }));

        Assert.Equal("http://fake-anthropic:9000/v1/messages", _handler.Request!.RequestUri!.ToString());
    }

    [Theory]
    [InlineData("https://api.anthropic.com", true)]
    [InlineData("http://localhost:9000", true)]
    [InlineData("", true)]
    [InlineData("not a url", false)]
    [InlineData("ftp://example.com", false)]
    public void AnthropicGatewayOptions_ValidatesBaseUrl(string baseUrl, bool expected) =>
        Assert.Equal(expected, new AnthropicGatewayOptions { BaseUrl = baseUrl }.HasValidBaseUrl());

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public HttpResponseMessage? NextResponse { get; set; }
        public Exception? Failure { get; set; }
        public HttpRequestMessage? Request { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            if (request.Content is not null)
                Body = await request.Content.ReadAsStringAsync(cancellationToken);
            if (Failure is not null)
                throw Failure;

            return NextResponse ?? throw new InvalidOperationException("No response configured");
        }
    }
}
