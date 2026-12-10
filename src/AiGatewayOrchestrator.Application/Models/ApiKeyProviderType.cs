namespace AiGatewayOrchestrator.Application.Models;

/// <summary>
/// The OpenAI-compatible provider type: <c>{baseUrl}/v1/chat/completions</c> with <c>apiKey</c>
/// as a Bearer token.
/// </summary>
public static class ApiKeyProviderType
{
    public const string Name = "api-key";
    public const string BaseUrlCredential = "baseUrl";
    public const string ApiKeyCredential = "apiKey";

    public static bool Is(string providerType) =>
        string.Equals(providerType, Name, StringComparison.OrdinalIgnoreCase);
}
