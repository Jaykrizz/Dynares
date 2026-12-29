namespace DynaRes.Domain.Accounts;

/// <summary>A stored refresh token. Only the hash of the token value is kept.</summary>
public sealed class RefreshToken
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    public Guid UserId { get; init; }

    /// <summary>Groups every token issued from one sign-in, so a reused token can end the whole chain.</summary>
    public Guid FamilyId { get; init; }

    public required string TokenHash { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public DateTime ExpiresAtUtc { get; init; }

    public DateTime? RevokedAtUtc { get; set; }

    public bool IsActive(DateTime nowUtc) => RevokedAtUtc is null && ExpiresAtUtc > nowUtc;
}
