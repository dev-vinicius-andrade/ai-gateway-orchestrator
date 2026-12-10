using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.Services.Relay;

/// <summary>
/// The Claude Code session a request belongs to, and the upstream session id the relay shows a
/// gateway after repeated HTTP 502 answers. Claude Code puts its session id in
/// <c>metadata.user_id</c> (<c>user_..._account_..._session_&lt;uuid&gt;</c>, or a JSON text with a
/// <c>"session_id"</c>) and, in recent versions, in the <c>x-claude-code-session-id</c> header.
/// </summary>
internal static partial class ClaudeCodeSession
{
    /// <summary>The header value when present, else the session uuid of <c>metadata.user_id</c>, else <see cref="SessionKeys.Unknown"/>.</summary>
    public static string ResolveKey(MessagesRelayRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!string.IsNullOrWhiteSpace(request.ClientSessionId))
            return Cut(request.ClientSessionId.Trim());

        return FindSessionId(UserIdOf(request.Body))?.ToLowerInvariant() ?? SessionKeys.Unknown;
    }

    /// <summary>
    /// A copy of <paramref name="body"/> whose <c>metadata.user_id</c> carries
    /// <paramref name="upstreamSessionId"/> instead of the client's session id; the body itself
    /// when it has no session id to replace.
    /// </summary>
    public static JsonObject WithUpstreamSession(JsonObject body, Guid upstreamSessionId)
    {
        ArgumentNullException.ThrowIfNull(body);

        var userId = UserIdOf(body);
        if (userId is null || SessionIdPattern().Match(userId) is not { Success: true } match)
            return body;

        var group = match.Groups["id"];
        var rewritten = string.Concat(userId.AsSpan(0, group.Index), upstreamSessionId.ToString("D"), userId.AsSpan(group.Index + group.Length));
        var copy = body.DeepClone().AsObject();
        copy["metadata"]!["user_id"] = rewritten;
        return copy;
    }

    /// <summary>
    /// A uuid that is the same for every request of one client session to one gateway in one
    /// session generation, and different as soon as any of the three changes. Derived, not stored.
    /// </summary>
    public static Guid UpstreamSessionId(string clientSessionKey, Guid gatewayId, int generation)
    {
        ArgumentNullException.ThrowIfNull(clientSessionKey);

        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes($"{clientSessionKey}\n{gatewayId:N}\n{generation}"), hash);
        var bytes = hash[..16];
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x80); // version 8 (custom)
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80); // RFC 4122 variant
        return new Guid(bytes, bigEndian: true);
    }

    public static string? FindSessionId(string? userId) =>
        userId is not null && SessionIdPattern().Match(userId) is { Success: true } match ? match.Groups["id"].Value : null;

    private static string? UserIdOf(JsonObject body) =>
        RelayJson.GetString(body["metadata"] as JsonObject, "user_id");

    private static string Cut(string key) =>
        key.Length <= RelayEvent.MaxSessionKeyLength ? key : key[..RelayEvent.MaxSessionKeyLength];

    // "session_<uuid>" or the JSON form "session_id":"<uuid>".
    [GeneratedRegex("""session_(?:id"\s*:\s*")?(?<id>[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})""")]
    private static partial Regex SessionIdPattern();
}
