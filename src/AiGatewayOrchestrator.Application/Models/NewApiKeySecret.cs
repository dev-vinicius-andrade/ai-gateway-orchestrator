namespace AiGatewayOrchestrator.Application.Models;

/// <summary>
/// A freshly generated key: <see cref="Key"/> is handed to the caller once and never stored;
/// <see cref="Prefix"/> (display) and <see cref="Hash"/> (lookup) are stored.
/// </summary>
public sealed record NewApiKeySecret(string Key, string Prefix, string Hash)
{
    public override string ToString() => $"NewApiKeySecret {{ Prefix = {Prefix} }}";
}
