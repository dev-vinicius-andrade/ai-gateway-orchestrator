namespace AiGatewayOrchestrator.Infrastructure.Configuration;

public sealed class ApiKeyGatewayOptions
{
    public const string SectionName = "ApiKeyGateway";

    /// <summary>Base URL of the default OpenAI-compatible gateway, used only when models are
    /// listed without a configuration's own credentials (GET /api/models/{providerType}).</summary>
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

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    /// <summary>Apply pending EF Core migrations before the API starts serving requests.</summary>
    public bool MigrateOnStartup { get; set; } = true;
}

public sealed class DataProtectionKeyStorageOptions
{
    public const string SectionName = "DataProtection";

    /// <summary>Directory holding the Data Protection key ring. When unset the framework
    /// default location is used. Losing these keys makes stored credentials unreadable.</summary>
    public string? KeysPath { get; set; }
}
