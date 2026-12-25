using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Providers;

/// <summary>
/// Sends prompts to any OpenAI-compatible gateway (chat/completions) with an API key.
/// Credentials travel per-request on the HttpRequestMessage; the shared HttpClient never
/// holds them. ListModelsAsync asks the configuration's own baseUrl / apiKey when credentials
/// are given and falls back to the globally configured ApiKeyGateway options otherwise.
/// </summary>
internal sealed class ApiKeyGatewayProvider(
    HttpClient http,
    IOptions<ApiKeyGatewayOptions> options) : IGatewayProvider
{
    private const string ApiKeyKey = "apiKey";
    private const string BaseUrlKey = "baseUrl";
    private const string GatewayName = "API key gateway";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly IReadOnlyList<CredentialField> Fields =
    [
        new(BaseUrlKey, Required: true, Secret: false,
            Example: "https://api.openai.com", Description: "Base URL of the OpenAI-compatible service, without /v1."),
        new(ApiKeyKey, Required: true, Secret: true,
            Example: "sk-...", Description: "API key of that service."),
    ];

    public string ProviderType => "api-key";

    public IReadOnlyList<CredentialField> CredentialFields => Fields;

    public bool CanHandle(string providerType) =>
        string.Equals(providerType, ProviderType, StringComparison.OrdinalIgnoreCase);

    public async Task<GatewayResponse> SendPromptAsync(GatewayPrompt prompt, CancellationToken cancellationToken = default)
    {
        var endpoint = ResolveEndpoint(prompt.Credentials);
        using var request = BuildRequest(endpoint.Url("v1/chat/completions"), endpoint.ApiKey, prompt);
        var payload = await SendAsync<ChatCompletionsResponse>(request, cancellationToken);
        return ToGatewayResponse(payload, prompt.ModelId);
    }

    public async Task<IReadOnlyList<ModelInfo>> ListModelsAsync(
        IReadOnlyDictionary<string, string>? credentials,
        CancellationToken cancellationToken = default)
    {
        var endpoint = credentials is null ? DefaultEndpoint() : ResolveEndpoint(credentials);
        using var request = BuildModelsRequest(endpoint.Url("v1/models"), endpoint.ApiKey);
        var payload = await SendAsync<ModelsResponse>(request, cancellationToken);
        return ToModelInfos(payload);
    }

    private async Task<T?> SendAsync<T>(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            EnsureSuccess(response);

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, cancellationToken);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw ProviderRequestException.TimedOut(GatewayName, ex);
        }
        catch (HttpRequestException ex)
        {
            throw ProviderRequestException.Unreachable(GatewayName, ex);
        }
        catch (JsonException ex)
        {
            throw new ProviderRequestException($"{GatewayName} returned an unreadable payload", ex);
        }
    }

    // Credential-less listing keeps the historical behaviour: the globally configured
    // ApiKeyGateway options (BaseUrl / ApiKey). Missing settings are a gateway failure (502),
    // not a server fault.
    private GatewayEndpoint DefaultEndpoint()
    {
        var settings = options.Value;

        if (string.IsNullOrWhiteSpace(settings.BaseUrl) || string.IsNullOrWhiteSpace(settings.ApiKey))
            throw new ProviderRequestException($"{GatewayName} model listing is not configured");

        return new GatewayEndpoint(settings.BaseUrl, settings.ApiKey);
    }

    private static GatewayEndpoint ResolveEndpoint(IReadOnlyDictionary<string, string>? credentials) =>
        new(ResolveBaseUrl(credentials), ResolveApiKey(credentials));

    /// <summary>The gateway's <c>baseUrl</c> credential; throws <see cref="ProviderRequestException"/> when missing or not an absolute http(s) URL.</summary>
    internal static string ResolveBaseUrl(IReadOnlyDictionary<string, string>? credentials) =>
        credentials?.TryGetValue(BaseUrlKey, out var baseUrl) is true && !string.IsNullOrWhiteSpace(baseUrl)
            ? EnsureAbsoluteUrl(baseUrl)
            : throw new ProviderRequestException($"Missing '{BaseUrlKey}' credential for the API key gateway");

    private static string EnsureAbsoluteUrl(string baseUrl) =>
        Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? baseUrl
            : throw new ProviderRequestException($"The '{BaseUrlKey}' credential of the API key gateway is not an absolute http(s) URL");

    /// <summary>The gateway's <c>apiKey</c> credential; throws <see cref="ProviderRequestException"/> when missing.</summary>
    internal static string ResolveApiKey(IReadOnlyDictionary<string, string>? credentials) =>
        credentials?.TryGetValue(ApiKeyKey, out var apiKey) is true && !string.IsNullOrWhiteSpace(apiKey)
            ? apiKey
            : throw new ProviderRequestException($"Missing '{ApiKeyKey}' credential for the API key gateway");

    private static HttpRequestMessage BuildRequest(string uri, string apiKey, GatewayPrompt prompt)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = JsonContent.Create(BuildPayload(prompt), options: JsonOptions);
        return request;
    }

    private static HttpRequestMessage BuildModelsRequest(string uri, string apiKey)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        return request;
    }

    private static ChatCompletionsRequest BuildPayload(GatewayPrompt prompt) =>
        new(
            prompt.ModelId,
            MapEffort(prompt.EffortLevel),
            prompt.UltraMode,
            prompt.Messages
                .Select(m => new ChatCompletionsMessage(MapRole(m.Role), m.Content))
                .ToList());

    // Effort mapping (documented contract): low -> low, medium -> medium, high -> high.
    // max has no OpenAI-compatible counterpart, so it clamps to high (the strongest
    // supported reasoning_effort value).
    private static string MapEffort(EffortLevel effortLevel) => effortLevel switch
    {
        { Value: "max" } => "high",
        _ => effortLevel.Value,
    };

    private static string MapRole(string role) =>
        string.Equals(role, "assistant", StringComparison.OrdinalIgnoreCase) ? "assistant" : role;

    private static void EnsureSuccess(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
            return;

        throw ProviderRequestException.FromStatus(GatewayName, response.StatusCode);
    }

    private static GatewayResponse ToGatewayResponse(ChatCompletionsResponse? payload, string modelId)
    {
        var usage = payload?.Usage?.ToTokenUsage() ?? TokenUsage.None;
        var content = payload?.Choices?.FirstOrDefault()?.Message?.Content
            ?? throw new ProviderRequestException("API key gateway returned no completion content") { Usage = usage };

        // A blank reply is a failure so the routing engine fails over to the next gateway.
        if (string.IsNullOrWhiteSpace(content))
            throw new ProviderRequestException($"{GatewayName} returned empty content") { Usage = usage };

        return new GatewayResponse(content, payload.Model ?? modelId, payload.Usage?.CompletionTokens ?? 0) { Usage = usage };
    }

    private static IReadOnlyList<ModelInfo> ToModelInfos(ModelsResponse? payload) =>
        payload?.Data?
            .Select(m => new ModelInfo(m.Id, m.Id, SupportsUltraMode: false))
            .ToList()
        ?? throw new ProviderRequestException("API key gateway returned no model list");

    private sealed record ChatCompletionsRequest(
        string Model,
        [property: JsonPropertyName("reasoning_effort")] string ReasoningEffort,
        bool UltraMode,
        IReadOnlyList<ChatCompletionsMessage> Messages);

    private sealed record ChatCompletionsMessage(string Role, string Content);

    private sealed record ChatCompletionsResponse(
        string? Model,
        IReadOnlyList<ChatCompletionsChoice>? Choices,
        ChatCompletionsUsage? Usage);

    private sealed record ChatCompletionsChoice(ChatCompletionsMessage? Message);

    private sealed record ModelsResponse(IReadOnlyList<ModelsListItem>? Data);

    private sealed record ModelsListItem(string Id);

    private sealed record GatewayEndpoint(string BaseUrl, string ApiKey)
    {
        public string Url(string relativePath) => $"{BaseUrl.TrimEnd('/')}/{relativePath}";
    }
}
