using System.Text.RegularExpressions;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Application.Services;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services.Auth;

public sealed partial class SetupCodeServiceTests
{
    private readonly ListLogger<SetupCodeService> _logger = new();
    private readonly SetupCodeService _service;

    public SetupCodeServiceTests() => _service = new SetupCodeService(_logger);

    [GeneratedRegex("^First-run setup code: (?<code>[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4})\\. Open the web UI and enter it on the setup page\\.$")]
    private static partial Regex SetupCodeLine();

    private IReadOnlyList<string> LoggedCodes() =>
        _logger.Entries
            .Select(entry => SetupCodeLine().Match(entry.Message))
            .Where(match => match.Success)
            .Select(match => match.Groups["code"].Value)
            .ToList();

    private string IssueAndReadCode()
    {
        _service.Issue();
        return LoggedCodes()[^1];
    }

    [Fact]
    public void Issue_LogsOneWarningWithTheExactText()
    {
        _service.Issue();

        var entry = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Matches(SetupCodeLine(), entry.Message);
    }

    [Fact]
    public void Issue_CodesUseOnlyTheUnambiguousAlphabet()
    {
        for (var i = 0; i < 50; i++)
            _service.Issue();

        var codes = LoggedCodes();
        Assert.Equal(50, codes.Count);
        Assert.All(codes, code => Assert.DoesNotMatch("[IO01]", code));
        Assert.True(codes.Distinct().Count() > 45);
    }

    [Fact]
    public void Verify_ExactCode_IsAccepted()
    {
        var code = IssueAndReadCode();

        Assert.Equal(SetupCodeVerdict.Accepted, _service.Verify(code));
    }

    [Fact]
    public void Verify_IgnoresCaseSpacesAndDashes()
    {
        var code = IssueAndReadCode();
        var compact = code.Replace("-", "");
        var spaced = $"  {compact[..4].ToLowerInvariant()} {compact[4..8]} - {compact[8..].ToLowerInvariant()} ";

        Assert.Equal(SetupCodeVerdict.Accepted, _service.Verify(compact));
        Assert.Equal(SetupCodeVerdict.Accepted, _service.Verify(spaced));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("AAAA-AAAA-AAAA")]
    [InlineData("TOO-SHORT")]
    public void Verify_WrongCode_IsRejected(string? candidate)
    {
        var code = IssueAndReadCode();
        Assert.NotEqual("AAAA-AAAA-AAAA", code);

        Assert.Equal(SetupCodeVerdict.Rejected, _service.Verify(candidate));
    }

    [Fact]
    public void Verify_FifthWrongAttempt_ReplacesAndLogsANewCode()
    {
        var original = IssueAndReadCode();

        var verdicts = Enumerable.Range(0, 5).Select(_ => _service.Verify("wrong")).ToList();

        Assert.Equal([SetupCodeVerdict.Rejected, SetupCodeVerdict.Rejected, SetupCodeVerdict.Rejected, SetupCodeVerdict.Rejected, SetupCodeVerdict.RejectedAndReplaced], verdicts);
        var codes = LoggedCodes();
        Assert.Equal(2, codes.Count);
        Assert.NotEqual(original, codes[1]);
        Assert.Equal(SetupCodeVerdict.Rejected, _service.Verify(original));
        Assert.Equal(SetupCodeVerdict.Accepted, _service.Verify(codes[1]));
    }

    [Fact]
    public void Verify_AfterReplacement_CountsAttemptsAgainFromZero()
    {
        IssueAndReadCode();
        for (var i = 0; i < 5; i++)
            _service.Verify("wrong");

        var verdicts = Enumerable.Range(0, 4).Select(_ => _service.Verify("wrong"));

        Assert.All(verdicts, verdict => Assert.Equal(SetupCodeVerdict.Rejected, verdict));
    }

    [Fact]
    public void Complete_ClearsTheCodeAndNothingIsLoggedAgain()
    {
        var code = IssueAndReadCode();

        _service.Complete();
        _service.EnsureIssued();

        Assert.Equal(SetupCodeVerdict.SetupCompleted, _service.Verify(code));
        Assert.Single(LoggedCodes());
    }

    [Fact]
    public void EnsureIssued_KeepsTheCurrentCode()
    {
        IssueAndReadCode();

        _service.EnsureIssued();

        Assert.Single(LoggedCodes());
    }

    [Fact]
    public void EnsureIssued_WithoutCode_IssuesOne()
    {
        _service.EnsureIssued();

        Assert.Single(LoggedCodes());
    }

    [Fact]
    public void Verify_BeforeAnyCodeWasIssued_RejectsAndIssuesOne()
    {
        Assert.Equal(SetupCodeVerdict.Rejected, _service.Verify("ABCD-EFGH-JKLM"));

        Assert.Single(LoggedCodes());
    }

    [Fact]
    public void Verify_ConcurrentWrongAttempts_ReplaceTheCodeExactlyOncePerFive()
    {
        IssueAndReadCode();

        var verdicts = Enumerable.Range(0, 20).AsParallel().Select(_ => _service.Verify("wrong")).ToList();

        Assert.Equal(4, verdicts.Count(verdict => verdict == SetupCodeVerdict.RejectedAndReplaced));
        Assert.Equal(5, LoggedCodes().Count);
    }

    [Theory]
    [InlineData("ABCDEFGHJKLM", "ABCD-EFGH-JKLM")]
    public void Format_GroupsByFour(string code, string expected) =>
        Assert.Equal(expected, SetupCodeService.Format(code));
}
