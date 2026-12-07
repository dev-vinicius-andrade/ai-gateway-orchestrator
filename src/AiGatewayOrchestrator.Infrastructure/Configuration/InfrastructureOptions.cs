namespace AiGatewayOrchestrator.Infrastructure.Configuration;

public sealed class ApiKeyGatewayOptions
{
    public const string SectionName = "ApiKeyGateway";

    /// <summary>Base URL of the default OpenAI-compatible gateway, used only for
    /// ListModelsAsync (which carries no per-configuration credentials).</summary>
    public string BaseUrl { get; set; } = "https://api.openai.com";

    public string? ApiKey { get; set; }
}

public sealed class SummarizationOptions
{
    public const string SectionName = "Summarization";

    public string? BaseUrl { get; set; }
    public string? ApiKey { get; set; }
    public string? Model { get; set; }

    public SummarizationSettings? Resolve()
    {
        if (string.IsNullOrWhiteSpace(BaseUrl)
            || string.IsNullOrWhiteSpace(ApiKey)
            || string.IsNullOrWhiteSpace(Model))
            return null;

        return new SummarizationSettings(BaseUrl, ApiKey, Model);
    }
}

public sealed record SummarizationSettings(string BaseUrl, string ApiKey, string Model);
