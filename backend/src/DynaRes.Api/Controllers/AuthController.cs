using System.ComponentModel.DataAnnotations;
using DynaRes.Api.Auth;
using DynaRes.Api.Security;
using DynaRes.Application.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DynaRes.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/auth")]
[RequestSizeLimit(16 * 1024)]
public sealed class AuthController(IAuthService auth, RefreshCookie cookie) : ControllerBase
{
    /// <summary>Tells the web app how sign-up and password reset work on this server.</summary>
    [HttpGet("settings")]
    [ProducesResponseType<AuthSettings>(StatusCodes.Status200OK)]
    public IActionResult Settings() => Ok(auth.Settings);

    /// <summary>Starts a session, or returns 202 when the email must be verified first.</summary>
    [HttpPost("register")]
    [EnableRateLimiting(RateLimits.Email)]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<MessageResponse>(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken ct)
    {
        // Registering sets the refresh cookie only when verification is off.
        if (!auth.Settings.RequireEmailVerification && !RequireClientHeaderAttribute.IsPresent(Request))
        {
            return RequireClientHeaderAttribute.Missing();
        }

        var result = await auth.RegisterAsync(request.Email, request.Password, request.DisplayName, ct);
        if (!result.Succeeded)
        {
            return this.AuthProblem(result.Error, result.Messages);
        }

        return result.Value is { } session
            ? StartSession(session)
            : Accepted(new MessageResponse("Check your email to verify your account."));
    }

    [HttpPost("verify-email")]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> VerifyEmail(VerifyEmailRequest request, CancellationToken ct)
    {
        var result = await auth.ConfirmEmailAsync(request.UserId, request.Token, ct);
        return result.Succeeded ? NoContent() : this.AuthProblem(result.Error, result.Messages);
    }

    [HttpPost("resend-verification")]
    [EnableRateLimiting(RateLimits.Email)]
    public async Task<IActionResult> ResendVerification(EmailRequest request, CancellationToken ct)
    {
        await auth.ResendConfirmationAsync(request.Email, ct);
        return Accepted(new MessageResponse("If that account needs verifying, a new link is on its way."));
    }

    [HttpPost("login")]
    [EnableRateLimiting(RateLimits.Auth)]
    [RequireClientHeader]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct)
    {
        var result = await auth.LoginAsync(request.Email, request.Password, ct);
        return result.Succeeded ? StartSession(result.Value!) : this.AuthProblem(result.Error, result.Messages);
    }

    [HttpPost("refresh")]
    [RequireClientHeader]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Refresh(CancellationToken ct)
    {
        var token = cookie.Read(Request);
        if (string.IsNullOrEmpty(token))
        {
            return Unauthorized();
        }

        var result = await auth.RefreshAsync(token, ct);
        if (!result.Succeeded)
        {
            cookie.Clear(Response);
            return this.AuthProblem(result.Error, result.Messages);
        }

        return StartSession(result.Value!);
    }

    [HttpPost("logout")]
    [RequireClientHeader]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        var token = cookie.Read(Request);
        if (!string.IsNullOrEmpty(token))
        {
            await auth.LogoutAsync(token, ct);
        }

        cookie.Clear(Response);
        return NoContent();
    }

    [HttpPost("forgot-password")]
    [EnableRateLimiting(RateLimits.Email)]
    public async Task<IActionResult> ForgotPassword(EmailRequest request, CancellationToken ct)
    {
        var result = await auth.ForgotPasswordAsync(request.Email, ct);
        return result.Succeeded
            ? Accepted(new MessageResponse("If an account uses that email, a reset link is on its way."))
            : this.AuthProblem(result.Error, result.Messages);
    }

    [HttpPost("reset-password")]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken ct)
    {
        var result = await auth.ResetPasswordAsync(request.UserId, request.Token, request.NewPassword, ct);
        return result.Succeeded ? NoContent() : this.AuthProblem(result.Error, result.Messages);
    }

    private OkObjectResult StartSession(AuthSession session)
    {
        cookie.Write(Response, session.RefreshToken, session.RefreshTokenExpiresAtUtc);
        Response.Headers.CacheControl = "no-store";
        return Ok(new SessionResponse(session.AccessToken, session.AccessTokenExpiresAtUtc, session.User));
    }
}

public sealed record RegisterRequest(
    [Required, EmailAddress, MaxLength(256)] string Email,
    [Required, MaxLength(128)] string Password,
    [Required, MaxLength(100)] string DisplayName);

public sealed record LoginRequest(
    [Required, EmailAddress, MaxLength(256)] string Email,
    [Required, MaxLength(128)] string Password);

public sealed record EmailRequest([Required, EmailAddress, MaxLength(256)] string Email);

public sealed record VerifyEmailRequest([Required] Guid UserId, [Required, MaxLength(2048)] string Token);

public sealed record ResetPasswordRequest(
    [Required] Guid UserId,
    [Required, MaxLength(2048)] string Token,
    [Required, MaxLength(128)] string NewPassword);

public sealed record SessionResponse(string AccessToken, DateTime ExpiresAtUtc, UserProfile User);

public sealed record MessageResponse(string Message);
