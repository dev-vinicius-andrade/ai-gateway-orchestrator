using AiGatewayOrchestrator.Infrastructure.Security;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Security;

public sealed class AdminPasswordHasherTests
{
    private const string Password = "correct horse battery staple";

    private readonly AdminPasswordHasher _hasher = new();

    [Fact]
    public void Hash_IsSaltedAndNeverContainsThePassword()
    {
        var first = _hasher.Hash(Password);
        var second = _hasher.Hash(Password);

        Assert.NotEqual(first, second);
        Assert.DoesNotContain(Password, first, StringComparison.Ordinal);
    }

    [Fact]
    public void Verify_CorrectPassword_ReturnsTrue() =>
        Assert.True(_hasher.Verify(_hasher.Hash(Password), Password));

    [Theory]
    [InlineData("")]
    [InlineData("correct horse battery stapl")]
    [InlineData("Correct horse battery staple")]
    public void Verify_WrongPassword_ReturnsFalse(string provided) =>
        Assert.False(_hasher.Verify(_hasher.Hash(Password), provided));

    [Fact]
    public void VerifyAgainstDecoy_DoesNotThrow() =>
        _hasher.VerifyAgainstDecoy(Password);
}
