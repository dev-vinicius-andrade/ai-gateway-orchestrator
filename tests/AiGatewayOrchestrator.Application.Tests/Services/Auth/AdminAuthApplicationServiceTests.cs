using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services.Auth;

public sealed class AdminAuthApplicationServiceTests
{
    private const string Password = "a long enough password";
    private const string NewPassword = "another long password";
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    private readonly IAdminUserRepository _admins = Substitute.For<IAdminUserRepository>();
    private readonly IAdminPasswordHasher _hasher = Substitute.For<IAdminPasswordHasher>();
    private readonly ManualTimeProvider _time = new(Now.AddDays(1));
    private readonly ListLogger<AdminAuthApplicationService> _logger = new();
    private readonly AdminUser _admin = AdminUser.Create(AdminUsername.From("Admin"), "stored-hash", Now);

    public AdminAuthApplicationServiceTests()
    {
        _admins.AnyAsync(Arg.Any<CancellationToken>()).Returns(true);
        _admins.GetByUsernameAsync("admin", Arg.Any<CancellationToken>()).Returns(_admin);
        _admins.GetByIdAsync(_admin.Id, Arg.Any<CancellationToken>()).Returns(_admin);
        _hasher.Verify("stored-hash", Password).Returns(true);
        _hasher.Hash(NewPassword).Returns("new-hash");
    }

    private AdminAuthApplicationService CreateService() => new(_admins, _hasher, _time, _logger);

    [Fact]
    public async Task LoginAsync_CorrectCredentials_ReturnsTheSession()
    {
        var session = await CreateService().LoginAsync(new LoginRequest { Username = "admin", Password = Password });

        Assert.Equal(_admin.Id, session.AdminId);
        Assert.Equal("Admin", session.Username);
        Assert.Equal(_admin.SessionStamp, session.SessionStamp);
    }

    [Fact]
    public async Task LoginAsync_WrongPassword_ThrowsTheSameMessageAsUnknownUser()
    {
        var wrongPassword = await Assert.ThrowsAsync<WrongUsernameOrPasswordException>(() =>
            CreateService().LoginAsync(new LoginRequest { Username = "admin", Password = "wrong password!" }));
        var unknownUser = await Assert.ThrowsAsync<WrongUsernameOrPasswordException>(() =>
            CreateService().LoginAsync(new LoginRequest { Username = "nobody", Password = Password }));

        Assert.Equal("Wrong username or password.", wrongPassword.Message);
        Assert.Equal(wrongPassword.Message, unknownUser.Message);
        Assert.DoesNotContain(_logger.Entries, entry => entry.Message.Contains(Password, StringComparison.Ordinal));
    }

    [Fact]
    public async Task LoginAsync_UnknownUser_StillVerifiesAHash()
    {
        await Assert.ThrowsAsync<WrongUsernameOrPasswordException>(() =>
            CreateService().LoginAsync(new LoginRequest { Username = "nobody", Password = Password }));

        _hasher.Received(1).VerifyAgainstDecoy(Password);
    }

    [Fact]
    public async Task LoginAsync_MissingFields_AreWrongCredentials()
    {
        await Assert.ThrowsAsync<WrongUsernameOrPasswordException>(() => CreateService().LoginAsync(new LoginRequest()));
    }

    [Fact]
    public async Task LoginAsync_BeforeSetup_ThrowsSetupRequired()
    {
        _admins.AnyAsync(Arg.Any<CancellationToken>()).Returns(false);

        var exception = await Assert.ThrowsAsync<SetupRequiredException>(() =>
            CreateService().LoginAsync(new LoginRequest { Username = "admin", Password = Password }));

        Assert.Equal("Complete setup first.", exception.Message);
    }

    [Fact]
    public async Task ChangePasswordAsync_StoresNewHashAndReturnsANewStamp()
    {
        var before = _admin.SessionStamp;

        var session = await CreateService().ChangePasswordAsync(_admin.Id, new ChangePasswordRequest { CurrentPassword = Password, NewPassword = NewPassword });

        await _admins.Received(1).UpdateAsync(
            Arg.Is<AdminUser>(admin => admin.PasswordHash == "new-hash" && admin.PasswordChangedAt == Now.AddDays(1)),
            Arg.Any<CancellationToken>());
        Assert.NotEqual(before, session.SessionStamp);
        Assert.Equal(_admin.SessionStamp, session.SessionStamp);
    }

    [Fact]
    public async Task ChangePasswordAsync_WrongCurrentPassword_Throws()
    {
        var exception = await Assert.ThrowsAsync<WrongCurrentPasswordException>(() =>
            CreateService().ChangePasswordAsync(_admin.Id, new ChangePasswordRequest { CurrentPassword = "nope", NewPassword = NewPassword }));

        Assert.Equal("The current password is wrong.", exception.Message);
        await _admins.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("short")]
    public async Task ChangePasswordAsync_InvalidNewPassword_Throws(string? newPassword)
    {
        var exception = await Assert.ThrowsAsync<InvalidAdminAccountException>(() =>
            CreateService().ChangePasswordAsync(_admin.Id, new ChangePasswordRequest { CurrentPassword = Password, NewPassword = newPassword }));

        Assert.Equal("Password must be at least 12 characters.", exception.Message);
        await _admins.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    [Fact]
    public async Task IsSessionCurrentAsync_MatchesOnlyTheCurrentPasswordStamp()
    {
        var stamp = _admin.SessionStamp;

        Assert.True(await CreateService().IsSessionCurrentAsync(_admin.Id, stamp));
        Assert.False(await CreateService().IsSessionCurrentAsync(_admin.Id, stamp - 1));
        Assert.False(await CreateService().IsSessionCurrentAsync(Guid.NewGuid(), stamp));
    }
}
