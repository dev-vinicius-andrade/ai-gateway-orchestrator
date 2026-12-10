using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services.Auth;

public sealed class SetupApplicationServiceTests
{
    private const string Password = "a long enough password";
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    private readonly IAdminUserRepository _admins = Substitute.For<IAdminUserRepository>();
    private readonly IApiKeyApplicationService _apiKeys = Substitute.For<IApiKeyApplicationService>();
    private readonly ISetupCodeService _setupCode = Substitute.For<ISetupCodeService>();
    private readonly IAdminPasswordHasher _hasher = Substitute.For<IAdminPasswordHasher>();
    private readonly ListLogger<SetupApplicationService> _logger = new();

    public SetupApplicationServiceTests()
    {
        _hasher.Hash(Arg.Any<string>()).Returns(callInfo => $"hashed:{callInfo.Arg<string>().Length}");
        _admins.TryAddFirstAsync(Arg.Any<AdminUser>(), Arg.Any<CancellationToken>()).Returns(true);
        _setupCode.Verify(Arg.Any<string?>()).Returns(SetupCodeVerdict.Accepted);
        _apiKeys.CreateAsync(Arg.Any<CreateApiKeyRequest>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => new CreatedApiKeyResponse { Name = callInfo.Arg<CreateApiKeyRequest>().Name!, Key = "aigw_key" });
    }

    private SetupApplicationService CreateService(IAdminUserRepository? admins = null, ISetupCodeService? setupCode = null) =>
        new(admins ?? _admins, _apiKeys, setupCode ?? _setupCode, _hasher, new ManualTimeProvider(Now), _logger);

    private static SetupRequest Request(string? username = "admin", string? password = Password, string? code = "ABCD-EFGH-JKLM") =>
        new() { Username = username, Password = password, SetupCode = code };

    [Fact]
    public async Task IsSetupRequiredAsync_NoAdmin_ReturnsTrueAndEnsuresACodeExists()
    {
        Assert.True(await CreateService().IsSetupRequiredAsync());

        _setupCode.Received(1).EnsureIssued();
    }

    [Fact]
    public async Task IsSetupRequiredAsync_AdminExists_ReturnsFalseWithoutIssuing()
    {
        _admins.AnyAsync(Arg.Any<CancellationToken>()).Returns(true);

        Assert.False(await CreateService().IsSetupRequiredAsync());

        _setupCode.DidNotReceive().EnsureIssued();
    }

    [Fact]
    public async Task CompleteSetupAsync_CreatesAdminClearsCodeAndCreatesClaudeCodeKey()
    {
        var result = await CreateService().CompleteSetupAsync(Request(username: "  Admin "));

        await _admins.Received(1).TryAddFirstAsync(
            Arg.Is<AdminUser>(admin => admin.Username.Value == "Admin" && admin.PasswordHash == $"hashed:{Password.Length}" && admin.CreatedAt == Now),
            Arg.Any<CancellationToken>());
        _hasher.Received(1).Hash(Password);
        _setupCode.Received(1).Complete();
        await _apiKeys.Received(1).CreateAsync(Arg.Is<CreateApiKeyRequest>(request => request.Name == "Claude Code"), Arg.Any<CancellationToken>());
        Assert.Equal("Admin", result.Session.Username);
        Assert.Equal("aigw_key", result.ApiKey.Key);
        Assert.Equal(Now.ToUnixTimeMilliseconds(), result.Session.SessionStamp);
    }

    [Fact]
    public async Task CompleteSetupAsync_AdminExists_Throws409BeforeTouchingTheCode()
    {
        _admins.AnyAsync(Arg.Any<CancellationToken>()).Returns(true);

        await Assert.ThrowsAsync<SetupAlreadyCompleteException>(() => CreateService().CompleteSetupAsync(Request()));

        _setupCode.DidNotReceiveWithAnyArgs().Verify(default);
    }

    [Theory]
    [InlineData(null, Password, "Username must be between 1 and 64 characters.")]
    [InlineData("   ", Password, "Username must be between 1 and 64 characters.")]
    [InlineData("admin", "short", "Password must be at least 12 characters.")]
    [InlineData("admin", null, "Password must be at least 12 characters.")]
    public async Task CompleteSetupAsync_InvalidAccount_ThrowsWithoutConsumingACodeAttempt(string? username, string? password, string message)
    {
        var exception = await Assert.ThrowsAsync<InvalidAdminAccountException>(() => CreateService().CompleteSetupAsync(Request(username, password)));

        Assert.Equal(message, exception.Message);
        _setupCode.DidNotReceiveWithAnyArgs().Verify(default);
        await _admins.DidNotReceiveWithAnyArgs().TryAddFirstAsync(default!, default);
    }

    [Fact]
    public async Task CompleteSetupAsync_TooLongUsernameOrPassword_Throws()
    {
        await Assert.ThrowsAsync<InvalidAdminAccountException>(() => CreateService().CompleteSetupAsync(Request(username: new string('u', 65))));
        await Assert.ThrowsAsync<InvalidAdminAccountException>(() => CreateService().CompleteSetupAsync(Request(password: new string('p', 257))));
    }

    [Theory]
    [InlineData(SetupCodeVerdict.Rejected, "The setup code is not valid.")]
    [InlineData(SetupCodeVerdict.RejectedAndReplaced, "The setup code is not valid. A new code was written to the API log.")]
    public async Task CompleteSetupAsync_WrongCode_ThrowsAndCreatesNothing(SetupCodeVerdict verdict, string message)
    {
        _setupCode.Verify(Arg.Any<string?>()).Returns(verdict);

        var exception = await Assert.ThrowsAsync<InvalidSetupCodeException>(() => CreateService().CompleteSetupAsync(Request()));

        Assert.Equal(message, exception.Message);
        await _admins.DidNotReceiveWithAnyArgs().TryAddFirstAsync(default!, default);
        await _apiKeys.DidNotReceiveWithAnyArgs().CreateAsync(default!, default);
    }

    [Fact]
    public async Task CompleteSetupAsync_CodeAlreadyUsedInThisProcess_Throws409()
    {
        _setupCode.Verify(Arg.Any<string?>()).Returns(SetupCodeVerdict.SetupCompleted);

        await Assert.ThrowsAsync<SetupAlreadyCompleteException>(() => CreateService().CompleteSetupAsync(Request()));
    }

    [Fact]
    public async Task CompleteSetupAsync_LosesTheRaceForTheFirstAdmin_Throws409AndCreatesNoKey()
    {
        _admins.TryAddFirstAsync(Arg.Any<AdminUser>(), Arg.Any<CancellationToken>()).Returns(false);

        await Assert.ThrowsAsync<SetupAlreadyCompleteException>(() => CreateService().CompleteSetupAsync(Request()));

        _setupCode.DidNotReceive().Complete();
        await _apiKeys.DidNotReceiveWithAnyArgs().CreateAsync(default!, default);
    }

    [Fact]
    public async Task CompleteSetupAsync_SimultaneousRequests_CreateExactlyOneAdminAndOneKey()
    {
        var admins = new InMemoryAdminUserRepository();
        var codeLogger = new ListLogger<SetupCodeService>();
        var setupCode = new SetupCodeService(codeLogger);
        setupCode.Issue();
        var code = codeLogger.Entries.Single().Message.Split(' ')[3].TrimEnd('.');

        var attempts = Enumerable.Range(0, 8)
            .Select(i => Task.Run(() => CreateService(admins, setupCode).CompleteSetupAsync(Request(username: $"admin{i}", code: code))))
            .ToList();
        var outcomes = await Task.WhenAll(attempts.Select(CaptureAsync));

        Assert.Single(admins.Admins);
        Assert.Single(outcomes, outcome => outcome is null);
        Assert.All(outcomes.Where(outcome => outcome is not null), outcome => Assert.IsType<SetupAlreadyCompleteException>(outcome));
        await _apiKeys.Received(1).CreateAsync(Arg.Any<CreateApiKeyRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task IssueSetupCodeIfRequiredAsync_NoAdmin_IssuesACode()
    {
        await CreateService().IssueSetupCodeIfRequiredAsync();

        _setupCode.Received(1).Issue();
    }

    [Fact]
    public async Task IssueSetupCodeIfRequiredAsync_AdminExists_IssuesNothing()
    {
        _admins.AnyAsync(Arg.Any<CancellationToken>()).Returns(true);

        await CreateService().IssueSetupCodeIfRequiredAsync();

        _setupCode.DidNotReceive().Issue();
    }

    [Fact]
    public async Task ResetAdminsAsync_DeletesAdminsAndWarns()
    {
        _admins.DeleteAllAsync(Arg.Any<CancellationToken>()).Returns(1);

        await CreateService().ResetAdminsAsync();

        await _admins.Received(1).DeleteAllAsync(Arg.Any<CancellationToken>());
        var warning = Assert.Single(_logger.Entries, entry => entry.Level == LogLevel.Warning);
        Assert.Contains("Auth__ResetAdmin", warning.Message, StringComparison.Ordinal);
    }

    private static async Task<Exception?> CaptureAsync(Task task)
    {
        try
        {
            await task;
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }
}
