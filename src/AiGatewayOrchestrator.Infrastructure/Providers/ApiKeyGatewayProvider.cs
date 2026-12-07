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
/// holds them. The configured BaseUrl is used only for ListModelsAsync, which carries no
/// per-configuration credentials (deviation noted in the task report).
/// </summary>
internal sealed class ApiKeyGatewayProvider(
    HttpClient http,
    IOptions<ApiKeyGatewayOptions> options) : IGatewayProvider
{
    private const string ApiKeyKey = "apiKey";
    private const string BaseUrlKey = "baseUrl";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public bool CanHandle(string providerType) =>
        string.Equals(providerType, "api-key", StringComparison.OrdinalIgnoreCase);

    public async Task<GatewayResponse> SendPromptAsync(GatewayPrompt prompt, CancellationToken cancellationToken = default)
    {
        var baseUrl = ResolveBaseUrl(prompt.Credentials);
        var apiKey = ResolveApiKey(prompt.Credentials);
        var request = BuildRequest($"{baseUrl.TrimEnd('/')}/v1/chat/completions", apiKey, prompt);

        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            EnsureSuccess(response);

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var payload = await JsonSerializer.DeserializeAsync<ChatCompletionsResponse>(stream, JsonOptions, cancellationToken);
            return ToGatewayResponse(payload, prompt.ModelId);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ProviderRequestException("API key gateway request timed out", ex);
        }
    }

    public async Task<IReadOnlyList<ModelInfo>> ListModelsAsync(CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        ArgumentException.ThrowIfNullOrWhiteSpace(settings.BaseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(settings.ApiKey);
        var request = BuildModelsRequest($"{settings.BaseUrl.TrimEnd('/')}/v1/models", settings.ApiKey);

        using var response = await http.SendAsync(request, cancellationToken);
        EnsureSuccess(response);

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var payload = await JsonSerializer.DeserializeAsync<ModelsResponse>(stream, JsonOptions, cancellationToken);
        return ToModelInfos(payload);
    }

    private static string ResolveBaseUrl(IReadOnlyDictionary<string, string>? credentials) =>
        credentials?.TryGetValue(BaseUrlKey, out var baseUrl) is true && !string.IsNullOrWhiteSpace(baseUrl)
            ? baseUrl
            : throw new ProviderRequestException($"Missing '{BaseUrlKey}' credential for the API key gateway");

    private static string ResolveApiKey(IReadOnlyDictionary<string, string>? credentials) =>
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

        throw new ProviderRequestException(
            $"API key gateway returned {(int)response.StatusCode} ({response.StatusCode})");
    }

    private static GatewayResponse ToGatewayResponse(ChatCompletionsResponse? payload, string modelId)
    {
        var content = payload?.Choices?.FirstOrDefault()?.Message?.Content
            ?? throw new ProviderRequestException("API key gateway returned no completion content");

        return new GatewayResponse(content, payload.Model ?? modelId, payload.Usage?.CompletionTokens ?? 0);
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

    private sealed record ChatCompletionsUsage([property: JsonPropertyName("completion_tokens")] int? CompletionTokens);

    private sealed record ModelsResponse(IReadOnlyList<ModelsListItem>? Data);

    private sealed record ModelsListItem(string Id);
}
