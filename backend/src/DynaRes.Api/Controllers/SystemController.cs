using DynaRes.Application.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DynaRes.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/system")]
public sealed class SystemController(IDatabaseStatus database, IWebHostEnvironment environment) : ControllerBase
{
    [HttpGet("status")]
    [ProducesResponseType<SystemStatusResponse>(StatusCodes.Status200OK)]
    public async Task<SystemStatusResponse> GetStatus(CancellationToken cancellationToken)
    {
        var status = await database.GetAsync(cancellationToken);
        return new SystemStatusResponse("DynaRes", environment.EnvironmentName, status);
    }
}

public sealed record SystemStatusResponse(string Name, string Environment, DatabaseStatus Database);
