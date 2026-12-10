using AiGatewayOrchestrator.Application.Models;

namespace AiGatewayOrchestrator.Application.Interfaces;

/// <summary>Generates managed API keys and computes the hash they are stored and looked up by.</summary>
public interface IApiKeySecrets
{
    NewApiKeySecret Generate();

    /// <summary>SHA-256 of the full key, lower-case hex.</summary>
    string ComputeHash(string key);
}
