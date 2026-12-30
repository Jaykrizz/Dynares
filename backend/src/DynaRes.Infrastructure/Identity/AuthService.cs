using System.Text;
using DynaRes.Application.Abstractions;
using DynaRes.Application.Accounts;
using DynaRes.Infrastructure.Email;
using Microsoft.AspNetCore.Identity;
using System.Buffers.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DynaRes.Infrastructure.Identity;

internal sealed class AuthService(
    UserManager<AppUser> users,
    TokenService tokens,
    IEmailSender email,
    IOptions<AuthOptions> options,
    IOptions<EmailOptions> emailOptions,
    TimeProvider clock,
    ILogger<AuthService> logger) : IAuthService, IAccountService
{
    private readonly AuthOptions _options = options.Value;

    public AuthSettings Settings => new(_options.RequireEmailVerification, emailOptions.Value.CanSend);

    public async Task<AuthResult<AuthSession?>> RegisterAsync(string address, string password, string displayName, CancellationToken ct = default)
    {
        address = address.Trim();
        var user = new AppUser
        {
            UserName = address,
            Email = address,
            DisplayName = displayName.Trim(),
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime,
        };

        // Check the password first so the response does not depend on whether the email is taken.
        var passwordErrors = new List<string>();
        foreach (var validator in users.PasswordValidators)
        {
            var check = await validator.ValidateAsync(users, user, password);
            passwordErrors.AddRange(check.Errors.Select(e => e.Description));
        }

        if (passwordErrors.Count > 0)
        {
            return AuthResult<AuthSession?>.Fail(AuthError.InvalidRequest, [.. passwordErrors]);
        }

        var existing = await users.FindByEmailAsync(address);
        if (existing is not null)
        {
            if (!_options.RequireEmailVerification)
            {
                return EmailTaken();
            }

            if (existing.EmailConfirmed)
            {
                await email.SendAsync(new EmailMessage(address, "Your DynaRes account",
                    $"Someone tried to sign up for DynaRes with this email. You already have an account.\n\nLog in: {Link("/login")}\nReset your password: {Link("/forgot-password")}"), ct);
            }
            else
            {
                await SendConfirmationAsync(existing, ct);
            }

            return AuthResult<AuthSession?>.Ok(null);
        }

        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            // Another request can take the email after the check above.
            return !_options.RequireEmailVerification && created.Errors.Any(e =>
                e.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName))
                ? EmailTaken()
                : AuthResult<AuthSession?>.Fail(AuthError.InvalidRequest, [.. created.Errors.Select(e => e.Description)]);
        }

        logger.LogInformation("Account registered for user {UserId}", user.Id);
        if (!_options.RequireEmailVerification)
        {
            return AuthResult<AuthSession?>.Ok(await CreateSessionAsync(user, Guid.CreateVersion7(), ct));
        }

        await SendConfirmationAsync(user, ct);
        return AuthResult<AuthSession?>.Ok(null);
    }

    public async Task<AuthResult> ConfirmEmailAsync(Guid userId, string token, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        var decoded = Decode(token);
        if (user is null || decoded is null)
        {
            return InvalidLink();
        }

        var result = await users.ConfirmEmailAsync(user, decoded);
        return result.Succeeded ? AuthResult.Ok : InvalidLink();
    }

    public async Task ResendConfirmationAsync(string address, CancellationToken ct = default)
    {
        if (!_options.RequireEmailVerification)
        {
            return;
        }

        var user = await users.FindByEmailAsync(address.Trim());
        if (user is { EmailConfirmed: false })
        {
            await SendConfirmationAsync(user, ct);
        }
    }

    public async Task<AuthResult<AuthSession>> LoginAsync(string address, string password, CancellationToken ct = default)
    {
        var user = await users.FindByEmailAsync(address.Trim());
        if (user is null)
        {
            return AuthResult<AuthSession>.Fail(AuthError.InvalidCredentials, "The email or password is incorrect.");
        }

        if (await users.IsLockedOutAsync(user))
        {
            return AuthResult<AuthSession>.Fail(AuthError.LockedOut, "Too many failed attempts. Try again in a few minutes.");
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            logger.LogWarning("Failed sign-in for user {UserId}", user.Id);
            return AuthResult<AuthSession>.Fail(AuthError.InvalidCredentials, "The email or password is incorrect.");
        }

        await users.ResetAccessFailedCountAsync(user);

        if (MustVerify(user))
        {
            return AuthResult<AuthSession>.Fail(AuthError.EmailNotConfirmed, "Please verify your email before logging in.");
        }

        logger.LogInformation("User {UserId} signed in", user.Id);
        return AuthResult<AuthSession>.Ok(await CreateSessionAsync(user, Guid.CreateVersion7(), ct));
    }

    public async Task<AuthResult<AuthSession>> RefreshAsync(string refreshToken, CancellationToken ct = default)
    {
        var invalid = AuthResult<AuthSession>.Fail(AuthError.InvalidToken, "Your session has ended. Please log in again.");
        var stored = await tokens.FindAsync(refreshToken, ct);
        if (stored is null)
        {
            return invalid;
        }

        if (stored.RevokedAtUtc is not null)
        {
            // A token that was already used is being presented again, so end this sign-in.
            logger.LogWarning("Refresh token reuse detected for user {UserId}", stored.UserId);
            await tokens.RevokeFamilyAsync(stored.FamilyId, ct);
            return invalid;
        }

        if (!stored.IsActive(clock.GetUtcNow().UtcDateTime))
        {
            return invalid;
        }

        if (!await tokens.TryConsumeAsync(stored.Id, ct))
        {
            await tokens.RevokeFamilyAsync(stored.FamilyId, ct);
            return invalid;
        }

        var user = await users.FindByIdAsync(stored.UserId.ToString());
        if (user is null)
        {
            return invalid;
        }

        if (MustVerify(user))
        {
            await tokens.RevokeFamilyAsync(stored.FamilyId, ct);
            return invalid;
        }

        return AuthResult<AuthSession>.Ok(await CreateSessionAsync(user, stored.FamilyId, ct));
    }

    public async Task LogoutAsync(string refreshToken, CancellationToken ct = default)
    {
        var stored = await tokens.FindAsync(refreshToken, ct);
        if (stored is not null)
        {
            await tokens.RevokeFamilyAsync(stored.FamilyId, ct);
        }
    }

    public async Task<AuthResult> ForgotPasswordAsync(string address, CancellationToken ct = default)
    {
        // Checked before the lookup so the response does not reveal whether the account exists.
        if (!emailOptions.Value.CanSend)
        {
            return AuthResult.Fail(AuthError.EmailUnavailable, "Password reset is not available right now because email is not set up.");
        }

        var user = await users.FindByEmailAsync(address.Trim());
        if (user is null)
        {
            return AuthResult.Ok;
        }

        var token = Encode(await users.GeneratePasswordResetTokenAsync(user));
        var link = Link($"/reset-password?userId={user.Id}&token={token}");
        try
        {
            await email.SendAsync(new EmailMessage(user.Email!, "Reset your DynaRes password",
                $"Use this link to choose a new password:\n\n{link}\n\nIf you did not ask for this, you can ignore this email."), ct);
        }
        catch (Exception ex) when (!_options.RequireEmailVerification && ex is not OperationCanceledException)
        {
            // Mail may be half set up in this mode. An error here would reveal that the account exists,
            // and the exception text can hold the address, so only its type is logged.
            logger.LogError("Password reset email failed for user {UserId}: {ErrorType}", user.Id, ex.GetType().Name);
        }

        return AuthResult.Ok;
    }

    public async Task<AuthResult> ResetPasswordAsync(Guid userId, string token, string newPassword, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        var decoded = Decode(token);
        if (user is null || decoded is null)
        {
            return InvalidLink();
        }

        var result = await users.ResetPasswordAsync(user, decoded, newPassword);
        if (!result.Succeeded)
        {
            return result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken)) ? InvalidLink() : Invalid(result);
        }

        // Opening the reset link proves the user controls this inbox.
        user.EmailConfirmed = true;
        await users.UpdateAsync(user);
        await users.ResetAccessFailedCountAsync(user);
        await users.SetLockoutEndDateAsync(user, null);
        await tokens.RevokeAllForUserAsync(user.Id, ct);
        logger.LogInformation("Password reset for user {UserId}", user.Id);
        return AuthResult.Ok;
    }

    public async Task<bool> IsSessionValidAsync(Guid userId, string securityStamp, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        return user is not null && !MustVerify(user) && TokenService.StampFor(user) == securityStamp;
    }

    public async Task<UserProfile?> GetProfileAsync(Guid userId, CancellationToken ct = default) =>
        (await users.FindByIdAsync(userId.ToString()))?.ToProfile();

    public async Task<AuthResult<UserProfile>> UpdateProfileAsync(Guid userId, string displayName, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return AuthResult<UserProfile>.Fail(AuthError.NotFound, "Account not found.");
        }

        user.DisplayName = displayName.Trim();
        var result = await users.UpdateAsync(user);
        return result.Succeeded
            ? AuthResult<UserProfile>.Ok(user.ToProfile())
            : AuthResult<UserProfile>.Fail(AuthError.InvalidRequest, [.. result.Errors.Select(e => e.Description)]);
    }

    public async Task<AuthResult> ConfirmPasswordAsync(Guid userId, string password, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        return user is null ? AuthResult.Fail(AuthError.NotFound, "Account not found.") : await ConfirmAsync(user, password);
    }

    public async Task<AuthResult> DeleteAccountAsync(Guid userId, string password, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return AuthResult.Fail(AuthError.NotFound, "Account not found.");
        }

        var confirmed = await ConfirmAsync(user, password);
        if (!confirmed.Succeeded)
        {
            return confirmed;
        }

        // Resumes and sessions are removed with the user by cascading deletes.
        var result = await users.DeleteAsync(user);
        if (!result.Succeeded)
        {
            return Invalid(result);
        }

        logger.LogInformation("Account deleted for user {UserId}", userId);
        return AuthResult.Ok;
    }

    private bool MustVerify(AppUser user) => _options.RequireEmailVerification && !user.EmailConfirmed;

    private static AuthResult<AuthSession?> EmailTaken() =>
        AuthResult<AuthSession?>.Fail(AuthError.EmailTaken, "An account with this email already exists. Log in or use a different email.");

    private async Task<AuthResult> ConfirmAsync(AppUser user, string password)
    {
        if (await users.IsLockedOutAsync(user))
        {
            return AuthResult.Fail(AuthError.LockedOut, "Too many failed attempts. Try again in a few minutes.");
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            logger.LogWarning("Failed password confirmation for user {UserId}", user.Id);
            return AuthResult.Fail(AuthError.InvalidRequest, "The password is incorrect.");
        }

        await users.ResetAccessFailedCountAsync(user);
        return AuthResult.Ok;
    }

    private async Task<AuthSession> CreateSessionAsync(AppUser user, Guid familyId, CancellationToken ct)
    {
        var access = tokens.CreateAccessToken(user);
        var refresh = await tokens.CreateRefreshTokenAsync(user.Id, familyId, ct);
        return new AuthSession(access.Token, access.ExpiresAtUtc, refresh.Token, refresh.ExpiresAtUtc, user.ToProfile());
    }

    private async Task SendConfirmationAsync(AppUser user, CancellationToken ct)
    {
        var token = Encode(await users.GenerateEmailConfirmationTokenAsync(user));
        var link = Link($"/verify-email?userId={user.Id}&token={token}");
        await email.SendAsync(new EmailMessage(user.Email!, "Verify your DynaRes email",
            $"Welcome to DynaRes. Open this link to verify your email:\n\n{link}"), ct);
    }

    private string Link(string path) => _options.FrontendBaseUrl.TrimEnd('/') + path;

    private static string Encode(string token) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(token));

    private static string? Decode(string token)
    {
        try
        {
            return Encoding.UTF8.GetString(Base64Url.DecodeFromChars(token));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static AuthResult InvalidLink() =>
        AuthResult.Fail(AuthError.InvalidToken, "This link is invalid or has expired.");

    private static AuthResult Invalid(IdentityResult result) =>
        AuthResult.Fail(AuthError.InvalidRequest, [.. result.Errors.Select(e => e.Description)]);
}
