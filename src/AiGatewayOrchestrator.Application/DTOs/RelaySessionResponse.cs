using AiGatewayOrchestrator.Application.Models;

namespace AiGatewayOrchestrator.Application.DTOs;

/// <summary>One client session in <c>GET /api/sessions</c>.</summary>
public sealed class RelaySessionResponse
{
    public string SessionKey { get; set; } = "";
    public DateTimeOffset FirstSeenAt { get; set; }
    public DateTimeOffset LastActivityAt { get; set; }

    /// <summary>Relayed <c>/v1/messages</c> calls (request-started events).</summary>
    public int Requests { get; set; }

    /// <summary>Calls that ended without a reply (request-failed events).</summary>
    public int FailedRequests { get; set; }

    public int Switches { get; set; }
    public int Takeovers { get; set; }

    /// <summary>Gateway of the session's latest event that names one.</summary>
    public string? LastGatewayName { get; set; }

    public string? LastPromptPreview { get; set; }

    public static explicit operator RelaySessionResponse(RelaySessionSummary summary) =>
        new()
        {
            SessionKey = summary.SessionKey,
            FirstSeenAt = summary.FirstSeenAt.ToUniversalTime(),
            LastActivityAt = summary.LastActivityAt.ToUniversalTime(),
            Requests = summary.Requests,
            FailedRequests = summary.FailedRequests,
            Switches = summary.Switches,
            Takeovers = summary.Takeovers,
            LastGatewayName = summary.LastGatewayName,
            LastPromptPreview = summary.LastPromptPreview,
        };
}
