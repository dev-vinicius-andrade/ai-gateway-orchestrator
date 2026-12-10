using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

/// <summary>
/// End-to-end tests of the Anthropic-compatible relay through the real pipeline and the real
/// upstream adapter; only the network is replaced by <see cref="FakeAnthropicHandler"/>.
/// </summary>
public sealed class MessagesEndpointTests
{
    private const string PrimaryToken = "oauth-primary-secret";
    private const string BackupToken = "oauth-backup-secret";

    private static readonly GatewayConfiguration Primary = Gateway("Primary", 1, "claude-opus-5-5", PrimaryToken);
    private static readonly GatewayConfiguration Backup = Gateway("Backup", 2, "claude-sonnet-5-5", BackupToken);

    private static GatewayConfiguration Gateway(string name, int priority, string modelId, string token) =>
        GatewayConfiguration.Create(
            name,
            "anthropic-subscription",
            Priority.From(priority),
            modelId,
            EffortLevel.High,
            ultraMode: false,
            new Dictionary<string, string> { ["oauthAccessToken"] = token });

    private static GatewayApiFactory CreateFactory(FakeAnthropicHandler handler, params GatewayConfiguration[] gateways)
    {
        // One pass over the gateways (no retry rounds): the retry loop has its own tests.
        var factory = new GatewayApiFactory(settings: new Dictionary<string, string> { ["MessagesRelay:RetryDelays"] = "" }) { UpstreamHandler = handler };
        factory.UseConfigurations(gateways);
        return factory;
    }

    private static HttpClient CreateClaudeCodeClient(GatewayApiFactory factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation("x-api-key", GatewayApiFactory.TestApiKey);
        client.DefaultRequestHeaders.TryAddWithoutValidation("anthropic-version", "2023-06-01");
        client.DefaultRequestHeaders.TryAddWithoutValidation("anthropic-beta", "claude-code-20250219");
        return client;
    }

    private static StringContent Body(bool stream) =>
        new($$"""
            {
              "model": "claude-from-claude-code",
              "max_tokens": 512,
              "stream": {{(stream ? "true" : "false")}},
              "messages": [{ "role": "user", "content": "Say hello world" }]
            }
            """, Encoding.UTF8, "application/json");

    [Fact]
    public async Task Stream_FirstGatewayDropsMidStream_ClientReceivesOneMergedMessage()
    {
        var handler = new FakeAnthropicHandler();
        handler.RespondTo(PrimaryToken, () => FakeAnthropicHandler.DroppingStream(
            Event("message_start", """{"type":"message_start","message":{"id":"msg_primary","type":"message","role":"assistant","content":[],"model":"claude-opus-5-5","usage":{"input_tokens":9,"output_tokens":1}}}""") +
            Event("content_block_start", """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""") +
            Event("content_block_delta", """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Hello wor"}}""")));
        handler.RespondTo(BackupToken, () => FakeAnthropicHandler.Stream(
            Event("message_start", """{"type":"message_start","message":{"id":"msg_backup","type":"message","role":"assistant","content":[],"model":"claude-sonnet-5-5","usage":{"input_tokens":20,"output_tokens":1}}}""") +
            ": keep-alive comment\n\n" +
            Event("content_block_start", """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""") +
            Event("content_block_delta", """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"ld!"}}""") +
            Event("content_block_stop", """{"type":"content_block_stop","index":0}""") +
            Event("message_delta", """{"type":"message_delta","delta":{"stop_reason":"end_turn","stop_sequence":null},"usage":{"output_tokens":4}}""") +
            Event("message_stop", """{"type":"message_stop"}""")));
        using var factory = CreateFactory(handler, Primary, Backup);
        using var client = CreateClaudeCodeClient(factory);

        using var response = await client.PostAsync("/v1/messages", Body(stream: true));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        var events = ParseSse(await response.Content.ReadAsStringAsync());
        Assert.Equal(
            ["message_start", "content_block_start", "content_block_delta", "content_block_delta", "content_block_stop", "message_delta", "message_stop"],
            events.Select(sseEvent => sseEvent.Event));
        Assert.Equal("msg_primary", (string?)events[0].Data["message"]!["id"]);
        Assert.All(events.Where(sseEvent => sseEvent.Event.StartsWith("content_block", StringComparison.Ordinal)),
            sseEvent => Assert.Equal(0, sseEvent.Data["index"]!.GetValue<int>()));
        Assert.Equal("Hello world!", string.Concat(events
            .Where(sseEvent => sseEvent.Event == "content_block_delta")
            .Select(sseEvent => (string?)sseEvent.Data["delta"]!["text"])));

        var backupRequest = Assert.Single(handler.RequestsWith(BackupToken));
        Assert.Equal("claude-sonnet-5-5", (string?)backupRequest.Body["model"]);
        var messages = backupRequest.Body["messages"]!.AsArray();
        Assert.Equal(3, messages.Count);
        Assert.Equal("Hello wor", (string?)messages[1]!["content"]![0]!["text"]);
        Assert.Equal("user", (string?)messages[2]!["role"]);
        Assert.Equal("oauth-2025-04-20,claude-code-20250219".Split(',').Order(), backupRequest.Betas.Order());
        Assert.False(backupRequest.HadClientKey);

        var entry = Assert.Single(factory.History.Entries);
        Assert.Equal(RoutingOutcome.Succeeded, entry.Outcome);
        Assert.Equal("Backup", entry.ServedByGatewayName);
        Assert.Equal("claude-sonnet-5-5", entry.ModelUsed);
        Assert.StartsWith("stream interrupted after 1 content blocks", entry.Attempts[0].FailureMessage);
        Assert.DoesNotContain(factory.Logs.Entries, log => log.Message.Contains(PrimaryToken, StringComparison.Ordinal));
    }

    [Fact]
    public async Task WithoutApiKey_Returns401AndDoesNotCallAnyGateway()
    {
        var handler = new FakeAnthropicHandler();
        using var factory = CreateFactory(handler, Primary);
        using var client = factory.CreateClient();

        using var response = await client.PostAsync("/v1/messages", Body(stream: false));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task LowercaseXApiKeyHeader_IsAccepted()
    {
        var handler = new FakeAnthropicHandler();
        handler.RespondTo(PrimaryToken, () => FakeAnthropicHandler.Json(HttpStatusCode.OK, """{"id":"msg_1","type":"message","content":[]}"""));
        using var factory = CreateFactory(handler, Primary);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation("x-api-key", GatewayApiFactory.TestApiKey);

        using var response = await client.PostAsync("/v1/messages", Body(stream: false));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task NonStream_FailsOverAndReturnsServingBodyVerbatim()
    {
        const string body = """{"id":"msg_backup","type":"message","content":[{"type":"text","text":"hi"}],"usage":{"input_tokens":3,"output_tokens":6}}""";
        var handler = new FakeAnthropicHandler();
        handler.RespondTo(PrimaryToken, () => FakeAnthropicHandler.Json((HttpStatusCode)529, """{"type":"error","error":{"type":"overloaded_error","message":"Overloaded"}}"""));
        handler.RespondTo(BackupToken, () => FakeAnthropicHandler.Json(HttpStatusCode.OK, body));
        using var factory = CreateFactory(handler, Primary, Backup);
        using var client = CreateClaudeCodeClient(factory);

        using var response = await client.PostAsync("/v1/messages", Body(stream: false));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(body, await response.Content.ReadAsStringAsync());
        var entry = Assert.Single(factory.History.Entries);
        Assert.Equal(6, entry.TokensUsed);
        Assert.Equal(["HTTP 529", null], entry.Attempts.Select(attempt => attempt.FailureMessage));
    }

    [Fact]
    public async Task NonStream_400_IsReturnedVerbatimWithoutFailover()
    {
        const string body = """{"type":"error","error":{"type":"invalid_request_error","message":"max_tokens: required"}}""";
        var handler = new FakeAnthropicHandler();
        handler.RespondTo(PrimaryToken, () => FakeAnthropicHandler.Json(HttpStatusCode.BadRequest, body));
        using var factory = CreateFactory(handler, Primary, Backup);
        using var client = CreateClaudeCodeClient(factory);

        using var response = await client.PostAsync("/v1/messages", Body(stream: true));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(body, await response.Content.ReadAsStringAsync());
        Assert.Empty(handler.RequestsWith(BackupToken));
    }

    [Fact]
    public async Task CountTokens_RelaysToCountTokensEndpointWithoutHistory()
    {
        var handler = new FakeAnthropicHandler();
        handler.RespondTo(PrimaryToken, () => FakeAnthropicHandler.Json(HttpStatusCode.OK, """{"input_tokens":42}"""));
        using var factory = CreateFactory(handler, Primary);
        using var client = CreateClaudeCodeClient(factory);

        using var response = await client.PostAsync("/v1/messages/count_tokens", Body(stream: false));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("""{"input_tokens":42}""", await response.Content.ReadAsStringAsync());
        Assert.Equal("/v1/messages/count_tokens", Assert.Single(handler.Requests).Path);
        Assert.Empty(factory.History.Entries);
    }

    [Fact]
    public async Task NoAnthropicGateway_Returns503InAnthropicErrorShape()
    {
        using var factory = CreateFactory(new FakeAnthropicHandler());
        using var client = CreateClaudeCodeClient(factory);

        using var response = await client.PostAsync("/v1/messages", Body(stream: true));

        await AssertAnthropicErrorAsync(response, HttpStatusCode.ServiceUnavailable, "api_error");
    }

    [Fact]
    public async Task AllGatewaysFail_Returns529OverloadedWithoutCredentials()
    {
        var handler = new FakeAnthropicHandler();
        handler.RespondTo(PrimaryToken, () => FakeAnthropicHandler.Json(HttpStatusCode.Unauthorized, "{}"));
        handler.RespondTo(BackupToken, () => throw new HttpRequestException("No such host: secret.internal"));
        using var factory = CreateFactory(handler, Primary, Backup);
        using var client = CreateClaudeCodeClient(factory);

        using var response = await client.PostAsync("/v1/messages", Body(stream: true));

        var message = await AssertAnthropicErrorAsync(response, (HttpStatusCode)529, "overloaded_error");
        Assert.Contains("Primary: HTTP 401", message);
        Assert.Contains("Backup: Anthropic gateway could not be reached", message);
        Assert.DoesNotContain("secret", message);
    }

    [Fact]
    public async Task InvalidJsonBody_Returns400InvalidRequestError()
    {
        using var factory = CreateFactory(new FakeAnthropicHandler(), Primary);
        using var client = CreateClaudeCodeClient(factory);

        using var response = await client.PostAsync("/v1/messages", new StringContent("[1,2", Encoding.UTF8, "application/json"));

        await AssertAnthropicErrorAsync(response, HttpStatusCode.BadRequest, "invalid_request_error");
    }

    [Fact]
    public async Task BodyOf31Megabytes_IsRelayedNotRejectedBySizeLimit()
    {
        var handler = new FakeAnthropicHandler();
        handler.RespondTo(PrimaryToken, () => FakeAnthropicHandler.Json(HttpStatusCode.OK, """{"id":"msg_big"}"""));
        using var factory = CreateFactory(handler, Primary);
        using var client = CreateClaudeCodeClient(factory);
        var largeText = new string('a', 31 * 1024 * 1024);
        var body = new StringContent(
            $$"""{"max_tokens":16,"messages":[{"role":"user","content":"{{largeText}}"}]}""",
            Encoding.UTF8,
            "application/json");

        using var response = await client.PostAsync("/v1/messages", body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(largeText.Length, ((string)Assert.Single(handler.Requests).Body["messages"]![0]!["content"]!).Length);
    }

    [Theory]
    [InlineData("v1/messages")]
    [InlineData("v1/messages/count_tokens")]
    public void MessagesEndpoints_AllowAnthropicsThirtyTwoMegabyteLimit(string route)
    {
        using var factory = new GatewayApiFactory();
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>();

        var endpoint = Assert.Single(endpoints, candidate => candidate.RoutePattern.RawText == route);

        Assert.Equal(32L * 1024 * 1024, endpoint.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize);
    }

    private static async Task<string> AssertAnthropicErrorAsync(HttpResponseMessage response, HttpStatusCode status, string errorType)
    {
        Assert.Equal(status, response.StatusCode);
        var error = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal("error", (string?)error["type"]);
        Assert.Equal(errorType, (string?)error["error"]!["type"]);
        return (string)error["error"]!["message"]!;
    }

    private static string Event(string name, string data) => $"event: {name}\ndata: {data}\n\n";

    private static List<(string Event, JsonObject Data)> ParseSse(string wire) =>
        [.. wire.Split("\n\n", StringSplitOptions.RemoveEmptyEntries).Select(ParseSseEvent)];

    private static (string Event, JsonObject Data) ParseSseEvent(string block)
    {
        var lines = block.Split('\n');
        var name = lines.Single(line => line.StartsWith("event: ", StringComparison.Ordinal))["event: ".Length..];
        var data = string.Join("\n", lines.Where(line => line.StartsWith("data: ", StringComparison.Ordinal)).Select(line => line["data: ".Length..]));
        return (name, JsonNode.Parse(data)!.AsObject());
    }
}

/// <summary>Stands in for api.anthropic.com: answers per Bearer token and records what each gateway received.</summary>
internal sealed class FakeAnthropicHandler : HttpMessageHandler
{
    private readonly Dictionary<string, Func<HttpResponseMessage>> _responses = [];
    private readonly List<RecordedRequest> _requests = [];

    public IReadOnlyList<RecordedRequest> Requests
    {
        get
        {
            lock (_requests)
                return [.. _requests];
        }
    }

    public IEnumerable<RecordedRequest> RequestsWith(string token) => Requests.Where(request => request.Token == token);

    public void RespondTo(string token, Func<HttpResponseMessage> respond) => _responses[token] = respond;

    public static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Stream(string wire) =>
        new(HttpStatusCode.OK) { Content = new StringContent(wire, Encoding.UTF8, "text/event-stream") };

    /// <summary>A 200 event stream that sends <paramref name="wire"/>, then the connection drops.</summary>
    public static HttpResponseMessage DroppingStream(string wire) =>
        new(HttpStatusCode.OK) { Content = new StreamContent(new DroppingResponseStream(Encoding.UTF8.GetBytes(wire))) };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var token = request.Headers.Authorization?.Parameter ?? "";
        var body = await request.Content!.ReadAsStringAsync(cancellationToken);
        lock (_requests)
            _requests.Add(new RecordedRequest(
                request.RequestUri!.AbsolutePath,
                token,
                JsonNode.Parse(body)!.AsObject(),
                request.Headers.TryGetValues("anthropic-beta", out var betas) ? [.. betas.SelectMany(value => value.Split(','))] : [],
                request.Headers.Contains("x-api-key")));

        return _responses.TryGetValue(token, out var respond)
            ? respond()
            : new HttpResponseMessage(HttpStatusCode.Unauthorized);
    }

    internal sealed record RecordedRequest(string Path, string Token, JsonObject Body, IReadOnlyList<string> Betas, bool HadClientKey);

    private sealed class DroppingResponseStream(byte[] prefix) : System.IO.Stream
    {
        private int _position;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _position; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => ReadCore(buffer.AsSpan(offset, count));

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(ReadCore(buffer.Span));

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            Task.FromResult(ReadCore(buffer.AsSpan(offset, count)));

        private int ReadCore(Span<byte> buffer)
        {
            if (_position >= prefix.Length)
                throw new IOException("The response ended prematurely.");

            var count = Math.Min(buffer.Length, prefix.Length - _position);
            prefix.AsSpan(_position, count).CopyTo(buffer);
            _position += count;
            return count;
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
