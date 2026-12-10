namespace AiGatewayOrchestrator.Application.Models;

/// <summary>
/// One client session as its timeline events add up: first and last event, how many calls it
/// made and how many failed, gateway switches and takeovers, the gateway of its latest event
/// that names one, and its latest prompt preview.
/// </summary>
public sealed record RelaySessionSummary(
    string SessionKey,
    DateTimeOffset FirstSeenAt,
    DateTimeOffset LastActivityAt,
    int Requests,
    int FailedRequests,
    int Switches,
    int Takeovers,
    string? LastGatewayName,
    string? LastPromptPreview);
