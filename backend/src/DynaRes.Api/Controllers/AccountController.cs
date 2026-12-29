using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using DynaRes.Api.Auth;
using DynaRes.Api.Security;
using DynaRes.Application.Accounts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DynaRes.Api.Controllers;

[ApiController]
[Route("api/account")]
[RequestSizeLimit(16 * 1024)]
public sealed class AccountController(IAccountService accounts, AccountDataService data, ILogger<AccountController> logger) : ControllerBase
{
    private static readonly JsonSerializerOptions ExportJson = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    [HttpGet("profile")]
    [ProducesResponseType<UserProfile>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetProfile(CancellationToken ct)
    {
        var profile = await accounts.GetProfileAsync(User.GetUserId(), ct);
        return profile is null ? NotFound() : Ok(profile);
    }

    [HttpPut("profile")]
    [ProducesResponseType<UserProfile>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateProfile(UpdateProfileRequest request, CancellationToken ct)
    {
        var result = await accounts.UpdateProfileAsync(User.GetUserId(), request.DisplayName, ct);
        return result.Succeeded ? Ok(result.Value) : this.AuthProblem(result.Error, result.Messages);
    }

    /// <summary>Downloads the account profile and every resume as JSON.</summary>
    [HttpGet("export")]
    [EnableRateLimiting(RateLimits.Export)]
    [ProducesResponseType<AccountDataExport>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> Export(CancellationToken ct)
    {
        var userId = User.GetUserId();
        var export = await data.ExportAsync(userId, ct);
        if (export is null)
        {
            return NotFound();
        }

        logger.LogInformation("Account data exported for user {UserId} with {ResumeCount} resumes", userId, export.Resumes.Count);
        return File(JsonSerializer.SerializeToUtf8Bytes(export, ExportJson), "application/json", "dynares-data.json");
    }

    /// <summary>Deletes every resume and keeps the account.</summary>
    [HttpDelete("resumes")]
    [EnableRateLimiting(RateLimits.Sensitive)]
    [ProducesResponseType<DeletedResumesResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteResumes(DeleteAccountRequest request, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var result = await data.DeleteResumesAsync(userId, request.Password, ct);
        if (!result.Succeeded)
        {
            return this.AuthProblem(result.Error, result.Messages);
        }

        logger.LogInformation("Deleted {ResumeCount} resumes for user {UserId}", result.Value, userId);
        return Ok(new DeletedResumesResponse(result.Value));
    }

    [HttpDelete]
    [EnableRateLimiting(RateLimits.Sensitive)]
    public async Task<IActionResult> Delete(DeleteAccountRequest request, CancellationToken ct)
    {
        var result = await accounts.DeleteAccountAsync(User.GetUserId(), request.Password, ct);
        return result.Succeeded ? NoContent() : this.AuthProblem(result.Error, result.Messages);
    }
}

public sealed record UpdateProfileRequest([Required, MaxLength(100)] string DisplayName);

public sealed record DeleteAccountRequest([Required, MaxLength(128)] string Password);

public sealed record DeletedResumesResponse(int Deleted);
