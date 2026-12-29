using Microsoft.AspNetCore.Mvc;

namespace DynaRes.Api.Controllers;

/// <summary>
/// Placeholder for the signed-in user's resumes. Resume storage arrives in a later phase,
/// so this returns an empty list and only establishes that the data is private.
/// </summary>
[ApiController]
[Route("api/resumes")]
public sealed class ResumesController : ControllerBase
{
    [HttpGet]
    public IReadOnlyList<ResumeSummary> List() => [];
}

public sealed record ResumeSummary(Guid Id, string Title);
