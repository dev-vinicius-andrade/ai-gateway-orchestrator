using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

public sealed class RoutingHistoryEndpointTests
{
    private const string Route = "/api/routing-history";
    private const string PromptsRoute = "/api/prompts";
    private const string PromptText = "what is the launch code?";
    private const string AnswerText = "the answer text";
    private const string FirstSecret = "first-oauth-secret";
    private const string SecondSecret = "second-api-key-secret";

    private static readonly string[] EntryProperties =
        ["id", "occurredAt", "outcome", "servedByGatewayId", "servedByGatewayName", "modelUsed", "tokensUsed", "inputTokens", "cacheReadTokens", "cacheWriteTokens", "durationMs", "attempts"];

    private static readonly string[] AttemptProperties =
        ["order", "gatewayId", "gatewayName", "providerType", "succeeded", "failureMessage", "modelId"];

    private static readonly DateTimeOffset BaseTime = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    private static readonly object PromptRequest = new { messages = new[] { new { role = "user", content = PromptText } } };

    [Fact]
    public async Task Get_Empty_Returns200WithEmptyArray()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(Route);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(JsonValueKind.Array, body.RootElement.ValueKind);
        Assert.Equal(0, body.RootElement.GetArrayLength());
    }

    [Fact]
    public async Task Get_ReturnsContractShapeWithExplicitNulls()
    {
        using var factory = new GatewayApiFactory();
        var gatewayA = Guid.NewGuid();
        var gatewayB = Guid.NewGuid();
        var served = new RoutingHistoryEntry(
            Guid.NewGuid(), BaseTime.AddMinutes(1), RoutingOutcome.Succeeded, gatewayB, "Gateway B", "gpt-4o", 42, 1500,
            [new RoutingAttempt(1, gatewayA, "Gateway A", "anthropic-subscription", false, "HTTP 529: overloaded"),
             new RoutingAttempt(2, gatewayB, "Gateway B", "api-key", true, null, "gpt-4o")],
            InputTokens: 7, CacheReadTokens: 900, CacheWriteTokens: 0);
        var failed = new RoutingHistoryEntry(
            Guid.NewGuid(), BaseTime, RoutingOutcome.Failed, null, null, null, null, 30,
            [new RoutingAttempt(1, gatewayA, "Gateway A", "anthropic-subscription", false, "timed out")]);
        await factory.History.AddAsync(failed);
        await factory.History.AddAsync(served);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(Route);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        var entries = body.RootElement.EnumerateArray().ToList();
        Assert.Equal(2, entries.Count);

        var first = entries[0];
        Assert.Equal(EntryProperties, PropertyNames(first));
        Assert.Equal(served.Id, first.GetProperty("id").GetGuid());
        Assert.Equal(BaseTime.AddMinutes(1), first.GetProperty("occurredAt").GetDateTimeOffset());
        Assert.Equal(TimeSpan.Zero, first.GetProperty("occurredAt").GetDateTimeOffset().Offset);
        Assert.Equal("succeeded", first.GetProperty("outcome").GetString());
        Assert.Equal(gatewayB, first.GetProperty("servedByGatewayId").GetGuid());
        Assert.Equal("Gateway B", first.GetProperty("servedByGatewayName").GetString());
        Assert.Equal("gpt-4o", first.GetProperty("modelUsed").GetString());
        Assert.Equal(42, first.GetProperty("tokensUsed").GetInt32());
        Assert.Equal(7, first.GetProperty("inputTokens").GetInt32());
        Assert.Equal(900, first.GetProperty("cacheReadTokens").GetInt32());
        Assert.Equal(0, first.GetProperty("cacheWriteTokens").GetInt32());
        Assert.Equal(1500, first.GetProperty("durationMs").GetInt64());
        var attempts = first.GetProperty("attempts").EnumerateArray().ToList();
        Assert.All(attempts, attempt => Assert.Equal(AttemptProperties, PropertyNames(attempt)));
        Assert.Equal(1, attempts[0].GetProperty("order").GetInt32());
        Assert.Equal(gatewayA, attempts[0].GetProperty("gatewayId").GetGuid());
        Assert.Equal("Gateway A", attempts[0].GetProperty("gatewayName").GetString());
        Assert.Equal("anthropic-subscription", attempts[0].GetProperty("providerType").GetString());
        Assert.False(attempts[0].GetProperty("succeeded").GetBoolean());
        Assert.Equal("HTTP 529: overloaded", attempts[0].GetProperty("failureMessage").GetString());
        Assert.Equal(2, attempts[1].GetProperty("order").GetInt32());
        Assert.True(attempts[1].GetProperty("succeeded").GetBoolean());
        Assert.Equal(JsonValueKind.Null, attempts[1].GetProperty("failureMessage").ValueKind);
        Assert.Equal(JsonValueKind.Null, attempts[0].GetProperty("modelId").ValueKind);
        Assert.Equal("gpt-4o", attempts[1].GetProperty("modelId").GetString());

        var second = entries[1];
        Assert.Equal(EntryProperties, PropertyNames(second));
        Assert.Equal("failed", second.GetProperty("outcome").GetString());
        Assert.Equal(JsonValueKind.Null, second.GetProperty("servedByGatewayId").ValueKind);
        Assert.Equal(JsonValueKind.Null, second.GetProperty("servedByGatewayName").ValueKind);
        Assert.Equal(JsonValueKind.Null, second.GetProperty("modelUsed").ValueKind);
        Assert.Equal(JsonValueKind.Null, second.GetProperty("tokensUsed").ValueKind);
        Assert.Equal(JsonValueKind.Null, second.GetProperty("inputTokens").ValueKind);
        Assert.Equal(JsonValueKind.Null, second.GetProperty("cacheReadTokens").ValueKind);
        Assert.Equal(JsonValueKind.Null, second.GetProperty("cacheWriteTokens").ValueKind);
    }

    [Fact]
    public async Task Get_WithoutLimit_AsksForDefault50()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(Route);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(RoutingHistoryLimit.From(50), factory.History.LastLimit);
    }

    [Fact]
    public async Task Get_EmptyLimit_AsksForDefault50()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync($"{Route}?limit=");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(RoutingHistoryLimit.From(50), factory.History.LastLimit);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(200)]
    public async Task Get_LimitInRange_Returns200AndHonoursLimit(int limit)
    {
        using var factory = new GatewayApiFactory();
        for (var i = 0; i < 3; i++)
            await factory.History.AddAsync(new RoutingHistoryEntry(Guid.NewGuid(), BaseTime.AddSeconds(i), RoutingOutcome.Failed, null, null, null, null, 1, []));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync($"{Route}?limit={limit}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(Math.Min(limit, 3), body.RootElement.GetArrayLength());
        Assert.Equal(RoutingHistoryLimit.From(limit), factory.History.LastLimit);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("201")]
    [InlineData("1000")]
    [InlineData("abc")]
    [InlineData("1.5")]
    public async Task Get_InvalidLimit_Returns400ProblemDetails(string limit)
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync($"{Route}?limit={limit}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(400, body.RootElement.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(body.RootElement.GetProperty("title").GetString()));
        Assert.Null(factory.History.LastLimit);
    }

    [Fact]
    public async Task Get_WithoutApiKey_Returns401()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(Route);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(factory.History.LastLimit);
    }

    [Fact]
    public async Task PromptWithFailover_ThenGet_ShowsEntryWithAttemptsInOrder()
    {
        using var factory = new GatewayApiFactory();
        factory.AddProvider("primary").RespondsWith(_ => throw new TestProviderException("Primary gateway returned HTTP 503"));
        factory.AddProvider("secondary").RespondsWith(_ => new GatewayResponse(AnswerText, "model-secondary", 11));
        factory.SummarizationClient.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("summary");
        var primary = GatewayApiFactory.CreateConfiguration("primary", 1, "model-primary", new Dictionary<string, string> { ["oauthAccessToken"] = FirstSecret });
        var secondary = GatewayApiFactory.CreateConfiguration("secondary", 2, "model-secondary", new Dictionary<string, string> { ["apiKey"] = SecondSecret });
        factory.UseConfigurations(primary, secondary);
        using var client = factory.CreateAuthenticatedClient();

        using var promptResponse = await client.PostAsJsonAsync(PromptsRoute, PromptRequest);
        using var response = await client.GetAsync(Route);

        Assert.Equal(HttpStatusCode.OK, promptResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        using var body = JsonDocument.Parse(raw);
        var entry = Assert.Single(body.RootElement.EnumerateArray().ToList());
        Assert.Equal("succeeded", entry.GetProperty("outcome").GetString());
        Assert.Equal(secondary.Id, entry.GetProperty("servedByGatewayId").GetGuid());
        Assert.Equal("config-secondary", entry.GetProperty("servedByGatewayName").GetString());
        Assert.Equal("model-secondary", entry.GetProperty("modelUsed").GetString());
        Assert.Equal(11, entry.GetProperty("tokensUsed").GetInt32());
        Assert.True(entry.GetProperty("durationMs").GetInt64() >= 0);
        var attempts = entry.GetProperty("attempts").EnumerateArray().ToList();
        Assert.Equal(2, attempts.Count);
        Assert.Equal(1, attempts[0].GetProperty("order").GetInt32());
        Assert.Equal(primary.Id, attempts[0].GetProperty("gatewayId").GetGuid());
        Assert.Equal("primary", attempts[0].GetProperty("providerType").GetString());
        Assert.False(attempts[0].GetProperty("succeeded").GetBoolean());
        Assert.Equal("Primary gateway returned HTTP 503", attempts[0].GetProperty("failureMessage").GetString());
        Assert.Equal(2, attempts[1].GetProperty("order").GetInt32());
        Assert.Equal(secondary.Id, attempts[1].GetProperty("gatewayId").GetGuid());
        Assert.True(attempts[1].GetProperty("succeeded").GetBoolean());
        AssertNoContentOrSecrets(raw);
    }

    [Fact]
    public async Task PromptAllFail_ThenGet_ShowsFailedEntryWithoutSecrets()
    {
        using var factory = new GatewayApiFactory();
        factory.AddProvider("primary").RespondsWith(_ => throw new InvalidOperationException($"rejected {FirstSecret}"));
        factory.AddProvider("secondary").RespondsWith(_ => throw new InvalidOperationException($"rejected {SecondSecret}"));
        factory.SummarizationClient.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("summary");
        factory.UseConfigurations(
            GatewayApiFactory.CreateConfiguration("primary", 1, "model-primary", new Dictionary<string, string> { ["oauthAccessToken"] = FirstSecret }),
            GatewayApiFactory.CreateConfiguration("secondary", 2, "model-secondary", new Dictionary<string, string> { ["apiKey"] = SecondSecret }));
        using var client = factory.CreateAuthenticatedClient();

        using var promptResponse = await client.PostAsJsonAsync(PromptsRoute, PromptRequest);
        using var response = await client.GetAsync(Route);

        Assert.Equal(HttpStatusCode.BadGateway, promptResponse.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        using var body = JsonDocument.Parse(raw);
        var entry = Assert.Single(body.RootElement.EnumerateArray().ToList());
        Assert.Equal("failed", entry.GetProperty("outcome").GetString());
        Assert.Equal(JsonValueKind.Null, entry.GetProperty("servedByGatewayId").ValueKind);
        Assert.Equal([1, 2], entry.GetProperty("attempts").EnumerateArray().Select(a => a.GetProperty("order").GetInt32()));
        AssertNoContentOrSecrets(raw);
    }

    [Fact]
    public async Task SeveralPrompts_ThenGet_NewestFirst()
    {
        using var factory = new GatewayApiFactory();
        var tokens = 0;
        factory.AddProvider("primary").RespondsWith(_ => new GatewayResponse("ok", "model-primary", ++tokens));
        factory.UseConfigurations(GatewayApiFactory.CreateConfiguration("primary", 1, "model-primary", new Dictionary<string, string>()));
        using var client = factory.CreateAuthenticatedClient();

        for (var i = 0; i < 3; i++)
        {
            using var promptResponse = await client.PostAsJsonAsync(PromptsRoute, PromptRequest);
            Assert.Equal(HttpStatusCode.OK, promptResponse.StatusCode);
            await Task.Delay(5);
        }

        using var response = await client.GetAsync(Route);
        using var body = await ReadJsonAsync(response);
        Assert.Equal([3, 2, 1], body.RootElement.EnumerateArray().Select(e => e.GetProperty("tokensUsed").GetInt32()));
    }

    [Fact]
    public async Task PromptWithNoConfigurations_RecordsNothing()
    {
        using var factory = new GatewayApiFactory();
        factory.UseConfigurations();
        using var client = factory.CreateAuthenticatedClient();

        using var promptResponse = await client.PostAsJsonAsync(PromptsRoute, PromptRequest);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, promptResponse.StatusCode);
        Assert.Empty(factory.History.Entries);
    }

    private static void AssertNoContentOrSecrets(string raw)
    {
        Assert.DoesNotContain(PromptText, raw);
        Assert.DoesNotContain(AnswerText, raw);
        Assert.DoesNotContain("summary", raw);
        Assert.DoesNotContain(FirstSecret, raw);
        Assert.DoesNotContain(SecondSecret, raw);
    }

    private static string[] PropertyNames(JsonElement element) =>
        [.. element.EnumerateObject().Select(property => property.Name)];

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private sealed class TestProviderException(string message) : GatewayProviderException(message);
}
