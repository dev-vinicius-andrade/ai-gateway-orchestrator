using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Xunit;

namespace AiGatewayOrchestrator.Domain.Tests;

public sealed class AdminAccountTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("admin", "admin")]
    [InlineData("  Admin  ", "Admin")]
    [InlineData("a", "a")]
    public void AdminUsername_From_TrimsAndKeepsCase(string input, string expected) =>
        Assert.Equal(expected, AdminUsername.From(input).Value);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AdminUsername_From_Blank_Throws(string? input)
    {
        var exception = Assert.Throws<InvalidAdminAccountException>(() => AdminUsername.From(input));
        Assert.Equal("Username must be between 1 and 64 characters.", exception.Message);
    }

    [Fact]
    public void AdminUsername_From_64CharactersIsValid_65Throws()
    {
        Assert.Equal(64, AdminUsername.From(new string('a', 64)).Value.Length);
        Assert.Throws<InvalidAdminAccountException>(() => AdminUsername.From(new string('a', 65)));
    }

    [Fact]
    public void AdminUsername_Normalized_IgnoresCaseAndSpaces()
    {
        Assert.Equal(AdminUsername.From("Admin").Normalized, AdminUsername.Normalize("  aDMIN "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short-pass1")]
    public void AdminPassword_From_ShorterThan12_Throws(string? password)
    {
        var exception = Assert.Throws<InvalidAdminAccountException>(() => AdminPassword.From(password));
        Assert.Equal("Password must be at least 12 characters.", exception.Message);
    }

    [Fact]
    public void AdminPassword_From_LengthBounds()
    {
        Assert.Equal(12, AdminPassword.From(new string('p', 12)).Value.Length);
        Assert.Equal(256, AdminPassword.From(new string('p', 256)).Value.Length);
        var exception = Assert.Throws<InvalidAdminAccountException>(() => AdminPassword.From(new string('p', 257)));
        Assert.Equal("Password must be at most 256 characters.", exception.Message);
    }

    [Fact]
    public void AdminPassword_IsNotTrimmed_AndToStringHidesIt()
    {
        var password = AdminPassword.From("  twelve chars  ");

        Assert.Equal("  twelve chars  ", password.Value);
        Assert.DoesNotContain("twelve", password.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AdminUser_Create_SetsBothTimestamps()
    {
        var admin = AdminUser.Create(AdminUsername.From("admin"), "hash", Now);

        Assert.NotEqual(Guid.Empty, admin.Id);
        Assert.Equal(Now, admin.CreatedAt);
        Assert.Equal(Now, admin.PasswordChangedAt);
        Assert.Equal("hash", admin.PasswordHash);
    }

    [Fact]
    public void AdminUser_ChangePasswordHash_InvalidatesEarlierSessionStamp()
    {
        var admin = AdminUser.Create(AdminUsername.From("admin"), "hash", Now);
        var stampBefore = admin.SessionStamp;

        admin.ChangePasswordHash("new-hash", Now.AddMinutes(5));

        Assert.Equal("new-hash", admin.PasswordHash);
        Assert.Equal(Now.AddMinutes(5), admin.PasswordChangedAt);
        Assert.Equal(Now, admin.CreatedAt);
        Assert.False(admin.IsSessionCurrent(stampBefore));
        Assert.True(admin.IsSessionCurrent(admin.SessionStamp));
    }

    [Fact]
    public void AdminUser_SessionStamp_SurvivesSubMillisecondTruncation()
    {
        var precise = Now.AddTicks(1234);
        var created = AdminUser.Create(AdminUsername.From("admin"), "hash", precise);
        var reloaded = AdminUser.Rehydrate(created.Id, created.Username, "hash", precise, precise.AddTicks(-4));

        Assert.True(reloaded.IsSessionCurrent(created.SessionStamp));
    }
}
