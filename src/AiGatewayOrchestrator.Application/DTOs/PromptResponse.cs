using AiGatewayOrchestrator.Application.Models;

namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class PromptResponse
{
    public string Content { get; set; } = "";
    public string ModelUsed { get; set; } = "";
    public int TokensUsed { get; set; }
    public string ServedByGatewayName { get; set; } = "";

    /// <summary>How many gateways were tried, including the one that answered.</summary>
    public int Attempts { get; set; }

    /// <summary>Id of the routing history entry for this prompt; null when recording failed.</summary>
    public Guid? HistoryEntryId { get; set; }

    public static implicit operator PromptResponse(RoutingResult result) =>
        new()
        {
            Content = result.Response.Content,
            ModelUsed = result.Response.ModelUsed,
            TokensUsed = result.Response.TokensUsed,
            ServedByGatewayName = result.ServedByGatewayName,
            Attempts = result.Attempts,
            HistoryEntryId = result.HistoryEntryId,
        };
}
