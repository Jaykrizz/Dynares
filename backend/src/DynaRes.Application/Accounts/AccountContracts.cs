namespace DynaRes.Application.Accounts;

public sealed record UserProfile(Guid Id, string Email, string DisplayName, bool EmailConfirmed, DateTime CreatedAtUtc);

public sealed record AuthSession(
    string AccessToken,
    DateTime AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTime RefreshTokenExpiresAtUtc,
    UserProfile User);

/// <summary>Settings the web app needs before anyone signs in.</summary>
public sealed record AuthSettings(bool RequireEmailVerification, bool PasswordResetAvailable);

public enum AuthError
{
    None,
    InvalidRequest,
    InvalidCredentials,
    EmailNotConfirmed,
    LockedOut,
    InvalidToken,
    NotFound,
    EmailTaken,
    EmailUnavailable,
}

public sealed record AuthResult(AuthError Error = AuthError.None, IReadOnlyList<string>? Messages = null)
{
    public bool Succeeded => Error == AuthError.None;

    public static AuthResult Ok { get; } = new();

    public static AuthResult Fail(AuthError error, params string[] messages) => new(error, messages);
}

public sealed record AuthResult<T>(T? Value, AuthError Error = AuthError.None, IReadOnlyList<string>? Messages = null)
{
    public bool Succeeded => Error == AuthError.None;

    public static AuthResult<T> Ok(T value) => new(value);

    public static AuthResult<T> Fail(AuthError error, params string[] messages) => new(default, error, messages);
}

public interface IAuthService
{
    AuthSettings Settings { get; }

    /// <summary>Returns a session, or no value when the user must verify their email first.</summary>
    Task<AuthResult<AuthSession?>> RegisterAsync(string email, string password, string displayName, CancellationToken ct = default);
    Task<AuthResult> ConfirmEmailAsync(Guid userId, string token, CancellationToken ct = default);
    Task ResendConfirmationAsync(string email, CancellationToken ct = default);
    Task<AuthResult<AuthSession>> LoginAsync(string email, string password, CancellationToken ct = default);
    Task<AuthResult<AuthSession>> RefreshAsync(string refreshToken, CancellationToken ct = default);
    Task LogoutAsync(string refreshToken, CancellationToken ct = default);
    Task<AuthResult> ForgotPasswordAsync(string email, CancellationToken ct = default);
    Task<AuthResult> ResetPasswordAsync(Guid userId, string token, string newPassword, CancellationToken ct = default);

    /// <summary>True when the user still exists and the session has not been invalidated.</summary>
    Task<bool> IsSessionValidAsync(Guid userId, string securityStamp, CancellationToken ct = default);
}

public interface IAccountService
{
    Task<UserProfile?> GetProfileAsync(Guid userId, CancellationToken ct = default);
    Task<AuthResult<UserProfile>> UpdateProfileAsync(Guid userId, string displayName, CancellationToken ct = default);
    Task<AuthResult> ConfirmPasswordAsync(Guid userId, string password, CancellationToken ct = default);
    Task<AuthResult> DeleteAccountAsync(Guid userId, string password, CancellationToken ct = default);
}
