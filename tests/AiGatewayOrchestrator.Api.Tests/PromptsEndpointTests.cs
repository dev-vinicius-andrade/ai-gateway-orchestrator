using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AiGatewayOrchestrator.Domain.Records;
using NSubstitute;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

public sealed class PromptsEndpointTests
{
    private const string Route = "/api/prompts";
    private const string FirstSecret = "first-oauth-secret";
    private const string SecondSecret = "second-api-key-secret";

    private static readonly IReadOnlyDictionary<string, string> FirstCredentials =
        new Dictionary<string, string> { ["oauthAccessToken"] = FirstSecret };

    private static readonly IReadOnlyDictionary<string, string> SecondCredentials =
        new Dictionary<string, string> { ["apiKey"] = SecondSecret, ["baseUrl"] = "https://second.test" };

    private static readonly object ValidRequest = new
    {
        messages = new[]
        {
            new { role = "system", content = "be brief" },
            new { role = "user", content = "what is 2+2?" },
        },
    };

    [Fact]
    public async Task Post_FirstGatewayAnswers_Returns200WithResponse()
    {
        using var factory = new GatewayApiFactory();
        GatewayPrompt? received = null;
        factory.AddProvider("primary").RespondsWith(prompt =>
        {
            received = prompt;
            return new GatewayResponse("4", "model-primary", 7);
        });
        factory.UseConfigurations(GatewayApiFactory.CreateConfiguration("primary", 1, "model-primary", FirstCredentials));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(Route, ValidRequest);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal("4", body.RootElement.GetProperty("content").GetString());
        Assert.Equal("model-primary", body.RootElement.GetProperty("modelUsed").GetString());
        Assert.Equal(7, body.RootElement.GetProperty("tokensUsed").GetInt32());
        Assert.Equal("config-primary", body.RootElement.GetProperty("servedByGatewayName").GetString());
        Assert.Equal(1, body.RootElement.GetProperty("attempts").GetInt32());
        Assert.Equal(Assert.Single(factory.History.Entries).Id, body.RootElement.GetProperty("historyEntryId").GetGuid());
        Assert.NotNull(received);
        Assert.Equal("what is 2+2?", received.Content);
        Assert.Equal([new ChatMessage("system", "be brief"), new ChatMessage("user", "what is 2+2?")], received.Messages);
        Assert.Equal("model-primary", received.ModelId);
        Assert.Equal(FirstSecret, received.Credentials?["oauthAccessToken"]);
    }

    [Fact]
    public async Task Post_FirstGatewayFails_SecondGetsSummarizedContextAndAnswers()
    {
        using var factory = new GatewayApiFactory();
        factory.AddProvider("primary").RespondsWith(_ => throw new InvalidOperationException("primary is down"));
        GatewayPrompt? secondReceived = null;
        factory.AddProvider("secondary").RespondsWith(prompt =>
        {
            secondReceived = prompt;
            return new GatewayResponse("four", "model-secondary", 3);
        });
        factory.SummarizationClient.SummarizeAsync(Arg.Any<string>(), "primary", Arg.Any<CancellationToken>())
            .Returns("user asked what 2+2 is");
        factory.UseConfigurations(
            GatewayApiFactory.CreateConfiguration("primary", 1, "model-primary", FirstCredentials),
            GatewayApiFactory.CreateConfiguration("secondary", 2, "model-secondary", SecondCredentials));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(Route, ValidRequest);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal("four", body.RootElement.GetProperty("content").GetString());
        Assert.Equal("model-secondary", body.RootElement.GetProperty("modelUsed").GetString());
        Assert.Equal("config-secondary", body.RootElement.GetProperty("servedByGatewayName").GetString());
        Assert.Equal(2, body.RootElement.GetProperty("attempts").GetInt32());
        Assert.Equal(Assert.Single(factory.History.Entries).Id, body.RootElement.GetProperty("historyEntryId").GetGuid());
        Assert.NotNull(secondReceived);
        // [caller system prompt, failure notice, summary (system), latest user question verbatim]
        Assert.Equal(4, secondReceived.Messages.Count);
        Assert.Equal(new ChatMessage("system", "be brief"), secondReceived.Messages[0]);
        Assert.Equal("system", secondReceived.Messages[1].Role);
        Assert.Contains("primary", secondReceived.Messages[1].Content);
        Assert.Equal(new ChatMessage("system", "user asked what 2+2 is"), secondReceived.Messages[2]);
        Assert.Equal(new ChatMessage("user", "what is 2+2?"), secondReceived.Messages[3]);
        Assert.Equal("model-secondary", secondReceived.ModelId);
        Assert.Same(SecondCredentials, secondReceived.Credentials);
    }

    [Fact]
    public async Task Post_HistoryStoreFails_Returns200WithNullHistoryEntryId()
    {
        using var factory = new GatewayApiFactory();
        factory.History.FailWrites = true;
        factory.AddProvider("primary").RespondsWith(_ => new GatewayResponse("4", "model-primary", 7));
        factory.UseConfigurations(GatewayApiFactory.CreateConfiguration("primary", 1, "model-primary", FirstCredentials));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(Route, ValidRequest);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal("4", body.RootElement.GetProperty("content").GetString());
        Assert.Equal("config-primary", body.RootElement.GetProperty("servedByGatewayName").GetString());
        Assert.Equal(1, body.RootElement.GetProperty("attempts").GetInt32());
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("historyEntryId").ValueKind);
    }

    [Fact]
    public async Task Post_AllGatewaysFail_Returns502WithoutLeakingCredentials()
    {
        using var factory = new GatewayApiFactory();
        factory.AddProvider("primary").RespondsWith(_ => throw new InvalidOperationException($"rejected {FirstSecret}"));
        factory.AddProvider("secondary").RespondsWith(_ => throw new InvalidOperationException($"rejected {SecondSecret}"));
        factory.SummarizationClient.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("summary");
        factory.UseConfigurations(
            GatewayApiFactory.CreateConfiguration("primary", 1, "model-primary", FirstCredentials),
            GatewayApiFactory.CreateConfiguration("secondary", 2, "model-secondary", SecondCredentials));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(Route, ValidRequest);

        await AssertProblemDetailsAsync(response, HttpStatusCode.BadGateway, "Bad Gateway");
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(FirstSecret, raw);
        Assert.DoesNotContain(SecondSecret, raw);
    }

    [Fact]
    public async Task Post_NoGatewaysConfigured_Returns503()
    {
        using var factory = new GatewayApiFactory();
        factory.AddProvider("primary");
        factory.UseConfigurations();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(Route, ValidRequest);

        await AssertProblemDetailsAsync(response, HttpStatusCode.ServiceUnavailable, "Service Unavailable");
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"messages":null}""")]
    [InlineData("""{"messages":[]}""")]
    [InlineData("""{"messages":[null]}""")]
    [InlineData("""{"messages":[{"content":"hi"}]}""")]
    [InlineData("""{"messages":[{"role":"   ","content":"hi"}]}""")]
    [InlineData("""{"messages":[{"role":"user"}]}""")]
    [InlineData("""{"messages":[{"role":"user","content":"  "}]}""")]
    [InlineData("""{"messages":[{"role":"tool","content":"hi"}]}""")]
    [InlineData("""{"messages":[{"role":"user","content":"hi"},{"role":"assistant","content":"hello"}]}""")]
    public async Task Post_InvalidConversation_Returns400WithoutRouting(string json)
    {
        using var factory = new GatewayApiFactory();
        var provider = factory.AddProvider("primary");
        factory.UseConfigurations(GatewayApiFactory.CreateConfiguration("primary", 1, "model-primary", FirstCredentials));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsync(Route, new StringContent(json, Encoding.UTF8, "application/json"));

        await AssertProblemDetailsAsync(response, HttpStatusCode.BadRequest, "Bad Request");
        await factory.Repository.DidNotReceiveWithAnyArgs().GetAllOrderedByPriorityAsync(default);
        await provider.DidNotReceiveWithAnyArgs().SendPromptAsync(default!, default);
    }

    [Fact]
    public async Task Post_EmptyBody_Returns400ProblemDetails()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsync(Route, new StringContent("", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(400, body.RootElement.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(body.RootElement.GetProperty("title").GetString()));
    }

    private static async Task AssertProblemDetailsAsync(HttpResponseMessage response, HttpStatusCode status, string title)
    {
        Assert.Equal(status, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal((int)status, body.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(title, body.RootElement.GetProperty("title").GetString());
        Assert.False(string.IsNullOrWhiteSpace(body.RootElement.GetProperty("detail").GetString()));
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());
}
