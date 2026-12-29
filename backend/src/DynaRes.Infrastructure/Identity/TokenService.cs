using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using DynaRes.Domain.Accounts;
using DynaRes.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace DynaRes.Infrastructure.Identity;

public static class AuthClaims
{
    public const string SessionStamp = "stamp";

    public static SymmetricSecurityKey CreateSigningKey(AuthOptions options)
    {
        var bytes = Encoding.UTF8.GetBytes(options.SigningKey);
        if (bytes.Length < 32)
        {
            throw new InvalidOperationException(
                "'Auth:SigningKey' must be at least 32 bytes. Set it with 'dotnet user-secrets' locally or the 'Auth__SigningKey' environment variable.");
        }

        return new SymmetricSecurityKey(bytes);
    }
}

internal sealed class TokenService(AppDbContext db, IOptions<AuthOptions> options, TimeProvider clock)
{
    private readonly AuthOptions _options = options.Value;

    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public static string StampFor(AppUser user) => Hash(user.SecurityStamp ?? "")[..32];

    public (string Token, DateTime ExpiresAtUtc) CreateAccessToken(AppUser user)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var expires = now.AddMinutes(_options.AccessTokenMinutes);
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email ?? ""),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                new Claim(AuthClaims.SessionStamp, StampFor(user)),
            ]),
            SigningCredentials = new SigningCredentials(AuthClaims.CreateSigningKey(_options), SecurityAlgorithms.HmacSha256),
        };

        return (new JsonWebTokenHandler().CreateToken(descriptor), expires);
    }

    public async Task<(string Token, DateTime ExpiresAtUtc)> CreateRefreshTokenAsync(Guid userId, Guid familyId, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var value = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(64));
        var token = new RefreshToken
        {
            UserId = userId,
            FamilyId = familyId,
            TokenHash = Hash(value),
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddDays(_options.RefreshTokenDays),
        };

        db.RefreshTokens.Add(token);
        await db.SaveChangesAsync(ct);
        return (value, token.ExpiresAtUtc);
    }

    public Task<RefreshToken?> FindAsync(string value, CancellationToken ct)
    {
        var hash = Hash(value);
        return db.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
    }

    /// <summary>Revokes one token only if it is still active. Returns false when another request got there first.</summary>
    public async Task<bool> TryConsumeAsync(Guid id, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var updated = await db.RefreshTokens
            .Where(t => t.Id == id && t.RevokedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAtUtc, now), ct);
        return updated == 1;
    }

    public Task RevokeFamilyAsync(Guid familyId, CancellationToken ct) =>
        RevokeAsync(db.RefreshTokens.Where(t => t.FamilyId == familyId), ct);

    public Task RevokeAllForUserAsync(Guid userId, CancellationToken ct) =>
        RevokeAsync(db.RefreshTokens.Where(t => t.UserId == userId), ct);

    private Task RevokeAsync(IQueryable<RefreshToken> tokens, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return tokens.Where(t => t.RevokedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAtUtc, now), ct);
    }
}
