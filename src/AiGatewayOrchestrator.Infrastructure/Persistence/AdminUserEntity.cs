namespace AiGatewayOrchestrator.Infrastructure.Persistence;

/// <summary>
/// Storage row of the admin account. <see cref="NormalizedUsername"/> (upper case) carries the
/// unique index, so usernames are unique ignoring case on every database provider.
/// </summary>
internal sealed class AdminUserEntity
{
    public Guid Id { get; set; }
    public string Username { get; set; } = "";
    public string NormalizedUsername { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset PasswordChangedAt { get; set; }
}
