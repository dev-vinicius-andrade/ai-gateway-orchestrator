using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Providers;

/// <summary>
/// Summarizes a conversation transcript through an OpenAI-compatible chat completion,
/// using the cheapest configured API-key gateway (Configuration: Summarization).
/// Deviation: the current abstractions cannot resolve "the cheapest configured
/// API-key gateway" at runtime, so the endpoint, key and model are injected as options.
/// On any failure this class logs a warning and throws, letting the ContextSummarizer
/// fall back to its heuristic (the documented contract chose throw over null).
/// </summary>
internal sealed class OpenAiTextSummarizationClient(
    HttpClient http,
    IOptions<SummarizationOptions> options,
    ILogger<OpenAiTextSummarizationClient> logger) : ITextSummarizationClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<string> SummarizeAsync(
        string conversationTranscript,
        string failedProviderType,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await SummarizeViaHttpAsync(conversationTranscript, failedProviderType, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Text summarization request failed for provider {FailedProviderType}",
                failedProviderType);
            throw;
        }
    }

    private async Task<string> SummarizeViaHttpAsync(
        string conversationTranscript,
        string failedProviderType,
        CancellationToken cancellationToken)
    {
        var settings = RequireSettings();
        var request = BuildRequest(settings, conversationTranscript, failedProviderType);

        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            EnsureSuccess(response);

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var payload = await JsonSerializer.DeserializeAsync<ChatCompletionsResponse>(stream, JsonOptions, cancellationToken);
            return ExtractSummary(payload);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ProviderRequestException("Summarization gateway request timed out", ex);
        }
    }

    private SummarizationSettings RequireSettings()
    {
        var settings = options.Value.Resolve();

        if (settings is null)
            throw new InvalidOperationException(
                "Summarization is not configured; set Summarization:BaseUrl, Summarization:ApiKey and Summarization:Model");

        return settings;
    }

    private static HttpRequestMessage BuildRequest(
        SummarizationSettings settings,
        string conversationTranscript,
        string failedProviderType)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"{settings.BaseUrl.TrimEnd('/')}/v1/chat/completions");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
        request.Content = JsonContent.Create(BuildPayload(settings, conversationTranscript, failedProviderType), options: JsonOptions);
        return request;
    }

    private static ChatCompletionsRequest BuildPayload(
        SummarizationSettings settings,
        string conversationTranscript,
        string failedProviderType) =>
        new(
            settings.Model,
            Messages:
            [
                new("system",
                    "You summarize interrupted AI conversations. Produce a concise summary of the " +
                    "transcript so a new assistant can continue seamlessly. Reply with the summary only."),
                new("user",
                    $"""
                    The previous gateway ({failedProviderType}) failed mid-conversation.

                    Transcript:
                    {conversationTranscript}
                    """),
            ]);

    private static void EnsureSuccess(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
            return;

        throw new ProviderRequestException(
            $"Summarization gateway returned {(int)response.StatusCode} ({response.StatusCode})");
    }

    private static string ExtractSummary(ChatCompletionsResponse? payload) =>
        payload?.Choices?.FirstOrDefault()?.Message?.Content
            ?? throw new ProviderRequestException("Summarization gateway returned no completion content");

    private sealed record ChatCompletionsRequest(
        string Model,
        IReadOnlyList<ChatCompletionsMessage> Messages);

    private sealed record ChatCompletionsMessage(string Role, string Content);

    private sealed record ChatCompletionsResponse(IReadOnlyList<ChatCompletionsChoice>? Choices);

    private sealed record ChatCompletionsChoice(ChatCompletionsMessage? Message);
}
