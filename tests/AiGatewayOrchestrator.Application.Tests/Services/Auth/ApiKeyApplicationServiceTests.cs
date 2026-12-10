using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using NSubstitute;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services.Auth;

public sealed class ApiKeyApplicationServiceTests
{
    private const string FullKey = "aigw_ABCDEFGHsecret";
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    private readonly IApiKeyRepository _repository = Substitute.For<IApiKeyRepository>();
    private readonly IApiKeySecrets _secrets = Substitute.For<IApiKeySecrets>();
    private readonly ManualTimeProvider _time = new(Now);
    private readonly ListLogger<ApiKeyApplicationService> _logger = new();

    public ApiKeyApplicationServiceTests()
    {
        _secrets.Generate().Returns(new NewApiKeySecret(FullKey, "ABCDEFGH", "the-hash"));
        _secrets.ComputeHash(FullKey).Returns("the-hash");
    }

    private ApiKeyApplicationService CreateService() => new(_repository, _secrets, _time, _logger);

    private ApiKey StoredKey(DateTimeOffset? lastUsedAt = null, DateTimeOffset? revokedAt = null) =>
        ApiKey.Rehydrate(Guid.NewGuid(), "Claude Code", "ABCDEFGH", "the-hash", Now.AddDays(-1), lastUsedAt, revokedAt);

    [Fact]
    public async Task CreateAsync_StoresHashOnlyAndReturnsTheKeyOnce()
    {
        var created = await CreateService().CreateAsync(new CreateApiKeyRequest { Name = " Laptop " });

        await _repository.Received(1).AddAsync(
            Arg.Is<ApiKey>(key => key.Name == "Laptop" && key.Hash == "the-hash" && key.Prefix == "ABCDEFGH" && key.CreatedAt == Now),
            Arg.Any<CancellationToken>());
        Assert.Equal(FullKey, created.Key);
        Assert.Equal("Laptop", created.Name);
        Assert.Equal("ABCDEFGH", created.Prefix);
        Assert.Null(created.LastUsedAt);
        Assert.Null(created.RevokedAt);
    }

    [Fact]
    public async Task CreateAsync_NeverLogsTheKeyOrHash()
    {
        await CreateService().CreateAsync(new CreateApiKeyRequest { Name = "Laptop" });

        var entry = Assert.Single(_logger.Entries);
        Assert.Contains("ABCDEFGH", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(FullKey, entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("the-hash", entry.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task CreateAsync_BlankName_ThrowsAndStoresNothing(string? name)
    {
        await Assert.ThrowsAsync<InvalidApiKeyNameException>(() => CreateService().CreateAsync(new CreateApiKeyRequest { Name = name }));

        await _repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task GetAllAsync_MapsWithoutKeyOrHash()
    {
        var key = StoredKey(revokedAt: Now);
        _repository.GetAllNewestFirstAsync(Arg.Any<CancellationToken>()).Returns([key]);

        var listed = Assert.Single(await CreateService().GetAllAsync());

        Assert.Equal(key.Id, listed.Id);
        Assert.Equal("Claude Code", listed.Name);
        Assert.Equal("ABCDEFGH", listed.Prefix);
        Assert.Equal(Now, listed.RevokedAt);
        Assert.DoesNotContain(typeof(ApiKeyResponse).GetProperties(), property => property.Name is "Key" or "Hash");
    }

    [Fact]
    public async Task RevokeAsync_ActiveKey_PersistsRevocation()
    {
        var key = StoredKey();
        _repository.GetByIdAsync(key.Id, Arg.Any<CancellationToken>()).Returns(key);

        await CreateService().RevokeAsync(key.Id);

        await _repository.Received(1).UpdateAsync(Arg.Is<ApiKey>(revoked => revoked.RevokedAt == Now), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RevokeAsync_AlreadyRevoked_IsANoOp()
    {
        var key = StoredKey(revokedAt: Now.AddHours(-1));
        _repository.GetByIdAsync(key.Id, Arg.Any<CancellationToken>()).Returns(key);

        await CreateService().RevokeAsync(key.Id);

        await _repository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    [Fact]
    public async Task RevokeAsync_UnknownKey_Throws() =>
        await Assert.ThrowsAsync<ApiKeyNotFoundException>(() => CreateService().RevokeAsync(Guid.NewGuid()));

    [Fact]
    public async Task AuthenticateAsync_ActiveKey_ReturnsIdentityAndRecordsFirstUse()
    {
        var key = StoredKey();
        _repository.GetByHashAsync("the-hash", Arg.Any<CancellationToken>()).Returns(key);

        var identity = await CreateService().AuthenticateAsync(FullKey);

        Assert.Equal(new ApiKeyIdentity(key.Id, "Claude Code"), identity);
        await _repository.Received(1).RecordUseAsync(key.Id, Now, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AuthenticateAsync_UsedLessThanAMinuteAgo_DoesNotWriteLastUsedAt()
    {
        var key = StoredKey(lastUsedAt: Now.AddSeconds(-59));
        _repository.GetByHashAsync("the-hash", Arg.Any<CancellationToken>()).Returns(key);

        Assert.NotNull(await CreateService().AuthenticateAsync(FullKey));

        await _repository.DidNotReceiveWithAnyArgs().RecordUseAsync(default, default, default);
    }

    [Fact]
    public async Task AuthenticateAsync_UsedAMinuteAgo_WritesLastUsedAt()
    {
        var key = StoredKey(lastUsedAt: Now.AddMinutes(-1));
        _repository.GetByHashAsync("the-hash", Arg.Any<CancellationToken>()).Returns(key);

        await CreateService().AuthenticateAsync(FullKey);

        await _repository.Received(1).RecordUseAsync(key.Id, Now, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AuthenticateAsync_RevokedKey_ReturnsNull()
    {
        _repository.GetByHashAsync("the-hash", Arg.Any<CancellationToken>()).Returns(StoredKey(revokedAt: Now));

        Assert.Null(await CreateService().AuthenticateAsync(FullKey));
        await _repository.DidNotReceiveWithAnyArgs().RecordUseAsync(default, default, default);
    }

    [Theory]
    [InlineData("")]
    [InlineData("aigw_")]
    [InlineData("sk-not-a-gateway-key")]
    public async Task AuthenticateAsync_NotAManagedKeyShape_SkipsTheLookup(string presented)
    {
        Assert.Null(await CreateService().AuthenticateAsync(presented));

        await _repository.DidNotReceiveWithAnyArgs().GetByHashAsync(default!, default);
    }

    [Fact]
    public async Task AuthenticateAsync_UnknownKey_ReturnsNull()
    {
        _secrets.ComputeHash("aigw_unknown").Returns("other-hash");

        Assert.Null(await CreateService().AuthenticateAsync("aigw_unknown"));
    }
}
