using System.Security.Cryptography;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.Entities;
using Microsoft.AspNetCore.Identity;

namespace AiGatewayOrchestrator.Infrastructure.Security;

/// <summary>
/// ASP.NET Core Identity's <see cref="PasswordHasher{TUser}"/> (PBKDF2, versioned hash format). The
/// user argument is unused by that hasher, so none is passed. Thread-safe; register as a singleton.
/// </summary>
internal sealed class AdminPasswordHasher : IAdminPasswordHasher
{
    private readonly PasswordHasher<AdminUser> _hasher = new();
    private readonly Lazy<string> _decoyHash;

    public AdminPasswordHasher() =>
        _decoyHash = new Lazy<string>(() => _hasher.HashPassword(null!, Convert.ToHexString(RandomNumberGenerator.GetBytes(16))));

    public string Hash(string password) => _hasher.HashPassword(null!, password);

    public bool Verify(string passwordHash, string providedPassword) =>
        _hasher.VerifyHashedPassword(null!, passwordHash, providedPassword) != PasswordVerificationResult.Failed;

    public void VerifyAgainstDecoy(string providedPassword) =>
        _hasher.VerifyHashedPassword(null!, _decoyHash.Value, providedPassword);
}
