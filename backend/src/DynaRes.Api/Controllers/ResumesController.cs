using DynaRes.Api.Auth;
using DynaRes.Api.Security;
using DynaRes.Application.Exports;
using DynaRes.Application.Resumes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;

namespace DynaRes.Api.Controllers;

/// <summary>The signed-in user's resumes. Resumes owned by anyone else are reported as not found.</summary>
[ApiController]
[Route("api/resumes")]
[RequestSizeLimit(1024 * 1024)]
public sealed class ResumesController(ResumeService resumes, ResumeExportService exports) : ControllerBase
{
    private Guid UserId => User.GetUserId();

    [HttpGet]
    [ProducesResponseType<PagedResult<ResumeSummary>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        int page = 1,
        int pageSize = ResumeService.DefaultPageSize,
        string? search = null,
        CancellationToken ct = default) =>
        Respond(await resumes.ListAsync(UserId, page, pageSize, search, ct), Ok);

    [HttpGet("{id:guid}")]
    [ProducesResponseType<ResumeDetail>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        Respond(await resumes.GetAsync(UserId, id, ct), Ok);

    /// <summary>Downloads the saved resume as a docx or pdf file.</summary>
    [HttpGet("{id:guid}/export/{format}")]
    [EnableRateLimiting(RateLimits.Export)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ResumeExportService.PdfContentType, ResumeExportService.DocxContentType)]
    public async Task<IActionResult> Export(Guid id, string format, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return Respond(await exports.ExportAsync(UserId, id, format, ct), file => File(file.Content, file.ContentType, file.FileName));
    }

    [HttpPost]
    [ProducesResponseType<ResumeDetail>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CreateResumeCommand command, CancellationToken ct) =>
        Respond(await resumes.CreateAsync(UserId, command, ct), Created);

    [HttpPut("{id:guid}")]
    [ProducesResponseType<ResumeDetail>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, UpdateResumeCommand command, CancellationToken ct) =>
        Respond(await resumes.UpdateAsync(UserId, id, command, ct), Ok);

    [HttpPatch("{id:guid}/title")]
    [ProducesResponseType<ResumeDetail>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Rename(Guid id, RenameResumeCommand command, CancellationToken ct) =>
        Respond(await resumes.RenameAsync(UserId, id, command, ct), Ok);

    [HttpPost("{id:guid}/duplicate")]
    [ProducesResponseType<ResumeDetail>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Duplicate(
        Guid id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] DuplicateResumeCommand? command,
        CancellationToken ct) =>
        Respond(await resumes.DuplicateAsync(UserId, id, command, ct), Created);

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, int? version, CancellationToken ct) =>
        Respond(await resumes.DeleteAsync(UserId, id, version, ct), _ => NoContent());

    private IActionResult Created(ResumeDetail resume) => CreatedAtAction(nameof(Get), new { id = resume.Id }, resume);

    private IActionResult Respond<T>(ResumeResult<T> result, Func<T, IActionResult> success)
    {
        switch (result.Error)
        {
            case ResumeError.None:
                return success(result.Value!);
            case ResumeError.NotFound:
                return Problem(statusCode: StatusCodes.Status404NotFound, title: "Resume not found.");
            case ResumeError.Invalid:
                return ValidationProblem(new ValidationProblemDetails(result.Errors!.ToDictionary(e => e.Key, e => e.Value)));
            case ResumeError.Conflict:
                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "This resume was changed somewhere else. Reload it and try again.",
                };
                problem.Extensions["code"] = "VersionConflict";
                problem.Extensions["currentVersion"] = result.CurrentVersion;
                return Conflict(problem);
            case ResumeError.LimitReached:
                return Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: $"You can have at most {ResumeLimits.MaxResumesPerUser} resumes.");
            default:
                throw new InvalidOperationException($"Unhandled resume error {result.Error}.");
        }
    }
}
