namespace AiGatewayOrchestrator.Application.Interfaces;

/// <summary>Hashes and verifies admin passwords (PBKDF2). Implementations never log a password.</summary>
public interface IAdminPasswordHasher
{
    string Hash(string password);

    bool Verify(string passwordHash, string providedPassword);

    /// <summary>
    /// Spends the same work as <see cref="Verify"/> against a fixed hash, so a sign-in for an unknown
    /// username takes as long as one with a wrong password.
    /// </summary>
    void VerifyAgainstDecoy(string providedPassword);
}
