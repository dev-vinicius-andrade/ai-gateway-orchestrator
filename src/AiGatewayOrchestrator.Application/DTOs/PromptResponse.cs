using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class PromptResponse
{
    public string Content { get; set; } = "";
    public string ModelUsed { get; set; } = "";
    public int TokensUsed { get; set; }

    public static implicit operator PromptResponse(GatewayResponse response) =>
        new()
        {
            Content = response.Content,
            ModelUsed = response.ModelUsed,
            TokensUsed = response.TokensUsed,
        };
}
