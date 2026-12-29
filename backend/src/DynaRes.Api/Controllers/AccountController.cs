using System.ComponentModel.DataAnnotations;
using DynaRes.Api.Auth;
using DynaRes.Application.Accounts;
using Microsoft.AspNetCore.Mvc;

namespace DynaRes.Api.Controllers;

[ApiController]
[Route("api/account")]
public sealed class AccountController(IAccountService accounts) : ControllerBase
{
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

    [HttpDelete]
    public async Task<IActionResult> Delete(DeleteAccountRequest request, CancellationToken ct)
    {
        var result = await accounts.DeleteAccountAsync(User.GetUserId(), request.Password, ct);
        return result.Succeeded ? NoContent() : this.AuthProblem(result.Error, result.Messages);
    }
}

public sealed record UpdateProfileRequest([Required, MaxLength(100)] string DisplayName);

public sealed record DeleteAccountRequest([Required, MaxLength(128)] string Password);
