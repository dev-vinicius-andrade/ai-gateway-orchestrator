using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using Xunit;

namespace AiGatewayOrchestrator.Domain.Tests;

public sealed class ApiKeyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    private static ApiKey NewKey(string name = "Claude Code") => ApiKey.Create(name, "abcdefgh", "hash", Now);

    [Fact]
    public void Create_TrimsNameAndStartsActiveAndUnused()
    {
        var key = NewKey("  Laptop  ");

        Assert.Equal("Laptop", key.Name);
        Assert.True(key.IsActive);
        Assert.Null(key.LastUsedAt);
        Assert.Null(key.RevokedAt);
        Assert.Equal(Now, key.CreatedAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_BlankName_Throws(string? name)
    {
        var exception = Assert.Throws<InvalidApiKeyNameException>(() => NewKey(name!));
        Assert.Equal("API key name must not be blank.", exception.Message);
    }

    [Fact]
    public void Create_NameLengthBounds()
    {
        Assert.Equal(100, NewKey(new string('n', 100)).Name.Length);
        var exception = Assert.Throws<InvalidApiKeyNameException>(() => NewKey(new string('n', 101)));
        Assert.Equal("API key name must be at most 100 characters.", exception.Message);
    }

    [Fact]
    public void Revoke_IsIdempotentAndKeepsFirstTime()
    {
        var key = NewKey();

        key.Revoke(Now.AddHours(1));
        key.Revoke(Now.AddHours(2));

        Assert.False(key.IsActive);
        Assert.Equal(Now.AddHours(1), key.RevokedAt);
    }

    [Fact]
    public void ShouldRecordUse_AtMostOncePerMinute()
    {
        var key = NewKey();
        Assert.True(key.ShouldRecordUse(Now));

        key.RecordUse(Now);

        Assert.False(key.ShouldRecordUse(Now.AddSeconds(59)));
        Assert.True(key.ShouldRecordUse(Now.AddMinutes(1)));
    }

    [Fact]
    public void NotFoundException_NamesTheId()
    {
        var id = Guid.NewGuid();
        Assert.Contains(id.ToString(), new ApiKeyNotFoundException(id).Message);
    }
}
