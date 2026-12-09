namespace AiGatewayOrchestrator.Application.Services.Relay;

/// <summary>
/// Decides what a non-2xx gateway answer means before anything reached the client.
/// 400 (invalid request) and 413 (request too large) describe the request itself: every
/// gateway would refuse it the same way, so it goes back to the client verbatim. Any other
/// status (401/403 bad token, 404, 408, 409, 429 rate limit, 5xx, 529 overloaded, ...) is
/// about that gateway, so the next one is tried.
/// </summary>
internal static class UpstreamFailoverPolicy
{
    public static bool RejectsRequest(int statusCode) => statusCode is 400 or 413;
}
