using System.Security.Cryptography;
using System.Text;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using Microsoft.Extensions.Logging;

namespace AiGatewayOrchestrator.Application.Services;

/// <summary>
/// Thread-safe in-memory setup code. Codes are 12 characters from an alphabet without look-alikes
/// (no I, O, 0 or 1), shown as <c>XXXX-XXXX-XXXX</c>. 32 symbols divide 256 evenly, so the
/// cryptographic generator draws them without bias.
/// </summary>
public sealed partial class SetupCodeService(ILogger<SetupCodeService> logger) : ISetupCodeService
{
    public const int MaxFailedAttempts = 5;
    public const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    public const int CodeLength = 12;
    private const int GroupLength = 4;

    private readonly Lock _gate = new();
    private string? _code;
    private int _failedAttempts;
    private bool _completed;

    public void Issue()
    {
        using var scope = _gate.EnterScope();
        IssueLocked();
    }

    public void EnsureIssued()
    {
        using var scope = _gate.EnterScope();
        if (_completed || _code is not null)
            return;

        IssueLocked();
    }

    public SetupCodeVerdict Verify(string? candidate)
    {
        using var scope = _gate.EnterScope();
        if (_completed)
            return SetupCodeVerdict.SetupCompleted;
        if (_code is null)
            return IssueAfterMissingCodeLocked();

        return Matches(candidate, _code) ? SetupCodeVerdict.Accepted : RecordFailureLocked();
    }

    public void Complete()
    {
        using var scope = _gate.EnterScope();
        _completed = true;
        _code = null;
        _failedAttempts = 0;
    }

    /// <summary>Upper case without spaces or dashes: the form codes are compared in.</summary>
    public static string Normalize(string? candidate) =>
        string.Concat((candidate ?? "").Where(c => c != '-' && !char.IsWhiteSpace(c))).ToUpperInvariant();

    /// <summary><c>ABCDEFGHJKLM</c> as <c>ABCD-EFGH-JKLM</c>.</summary>
    public static string Format(string code) =>
        string.Join('-', code.Chunk(GroupLength).Select(group => new string(group)));

    // Digests have a fixed length, so neither the content nor the length of the code leaks through an early exit.
    private static bool Matches(string? candidate, string code) =>
        CryptographicOperations.FixedTimeEquals(Digest(Normalize(candidate)), Digest(code));

    private static byte[] Digest(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

    private SetupCodeVerdict RecordFailureLocked()
    {
        _failedAttempts++;
        if (_failedAttempts < MaxFailedAttempts)
            return SetupCodeVerdict.Rejected;

        IssueLocked();
        return SetupCodeVerdict.RejectedAndReplaced;
    }

    // No code was issued at startup (the admin check failed): issue one now so the operator finds it in the log.
    private SetupCodeVerdict IssueAfterMissingCodeLocked()
    {
        IssueLocked();
        return SetupCodeVerdict.Rejected;
    }

    private void IssueLocked()
    {
        _code = RandomNumberGenerator.GetString(Alphabet, CodeLength);
        _failedAttempts = 0;
        LogSetupCode(logger, Format(_code));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "First-run setup code: {SetupCode}. Open the web UI and enter it on the setup page.")]
    private static partial void LogSetupCode(ILogger logger, string setupCode);
}
