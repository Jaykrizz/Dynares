using DynaRes.Domain.Resumes;

namespace DynaRes.Application.Resumes;

public sealed record ResumeSummary(Guid Id, string Title, string TemplateKey, int Version, DateTime CreatedAtUtc, DateTime UpdatedAtUtc);

public sealed record ResumeDetail(
    Guid Id,
    string Title,
    string TemplateKey,
    int Version,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    ResumeContent Content);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public sealed record CreateResumeCommand(string? Title, string? TemplateKey = null, ResumeContent? Content = null);

public sealed record UpdateResumeCommand(string? Title, string? TemplateKey, ResumeContent? Content, int? Version);

public sealed record RenameResumeCommand(string? Title, int? Version);

public sealed record DuplicateResumeCommand(string? Title = null);

public enum ResumeError
{
    None,
    Invalid,
    NotFound,
    Conflict,
    LimitReached,
}

public sealed record ResumeResult<T>(
    T? Value,
    ResumeError Error = ResumeError.None,
    IReadOnlyDictionary<string, string[]>? Errors = null,
    int? CurrentVersion = null)
{
    public bool Succeeded => Error == ResumeError.None;

    public static ResumeResult<T> Ok(T value) => new(value);
    public static ResumeResult<T> NotFound() => new(default, ResumeError.NotFound);
    public static ResumeResult<T> Invalid(ResumeValidator v) => new(default, ResumeError.Invalid, v.Errors);
    public static ResumeResult<T> Conflict(int? currentVersion) => new(default, ResumeError.Conflict, CurrentVersion: currentVersion);
    public static ResumeResult<T> LimitReached() => new(default, ResumeError.LimitReached);
}
