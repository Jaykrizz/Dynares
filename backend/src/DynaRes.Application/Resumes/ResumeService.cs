using System.Text;
using System.Text.Json;
using DynaRes.Domain.Resumes;

namespace DynaRes.Application.Resumes;

public sealed class ResumeService(IResumeRepository resumes, TimeProvider clock)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private DateTime Now
    {
        get
        {
            // Match MySQL's microsecond precision so responses agree with stored values.
            var now = clock.GetUtcNow().UtcDateTime;
            return now.AddTicks(-(now.Ticks % 10));
        }
    }

    public async Task<ResumeResult<PagedResult<ResumeSummary>>> ListAsync(
        Guid userId, int page, int pageSize, string? search, CancellationToken ct = default)
    {
        var v = new ResumeValidator();
        if (page < 1 || page > 10_000)
        {
            v.Add("page", "Page must be between 1 and 10000.");
        }

        if (pageSize < 1 || pageSize > MaxPageSize)
        {
            v.Add("pageSize", $"Page size must be between 1 and {MaxPageSize}.");
        }

        if (search is { Length: > Resume.TitleMaxLength })
        {
            v.Add("search", $"Use at most {Resume.TitleMaxLength} characters.");
        }

        if (!v.IsValid)
        {
            return ResumeResult<PagedResult<ResumeSummary>>.Invalid(v);
        }

        var term = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        var (items, total) = await resumes.ListAsync(userId, term, (page - 1) * pageSize, pageSize, ct);
        return ResumeResult<PagedResult<ResumeSummary>>.Ok(new(items, page, pageSize, total));
    }

    public async Task<ResumeResult<ResumeDetail>> GetAsync(Guid userId, Guid id, CancellationToken ct = default)
    {
        var resume = await resumes.FindAsync(userId, id, ct);
        return resume is null ? ResumeResult<ResumeDetail>.NotFound() : ResumeResult<ResumeDetail>.Ok(ToDetail(resume));
    }

    public async Task<IReadOnlyList<ResumeDetail>> ListAllAsync(Guid userId, CancellationToken ct = default) =>
        (await resumes.ListAllAsync(userId, ct)).Select(ToDetail).ToList();

    public Task<int> DeleteAllAsync(Guid userId, CancellationToken ct = default) => resumes.RemoveAllAsync(userId, ct);

    public async Task<ResumeResult<ResumeDetail>> CreateAsync(Guid userId, CreateResumeCommand command, CancellationToken ct = default)
    {
        var templateKey = command.TemplateKey ?? Resume.DefaultTemplateKey;
        var content = command.Content ?? ResumeContent.CreateDefault();
        var v = new ResumeValidator();
        v.Title(command.Title);
        v.TemplateKey(templateKey);
        v.Style(templateKey, content.Style);
        var json = Serialize(content, v);
        if (!v.IsValid)
        {
            return ResumeResult<ResumeDetail>.Invalid(v);
        }

        if (await resumes.CountAsync(userId, ct) >= ResumeLimits.MaxResumesPerUser)
        {
            return ResumeResult<ResumeDetail>.LimitReached();
        }

        var resume = Resume.Create(userId, command.Title!, templateKey, json, content.SchemaVersion, Now);
        resumes.Add(resume);
        await resumes.TrySaveAsync(ct);
        return ResumeResult<ResumeDetail>.Ok(ToDetail(resume));
    }

    public async Task<ResumeResult<ResumeDetail>> UpdateAsync(Guid userId, Guid id, UpdateResumeCommand command, CancellationToken ct = default)
    {
        var resume = await resumes.FindAsync(userId, id, ct);
        if (resume is null)
        {
            return ResumeResult<ResumeDetail>.NotFound();
        }

        var v = new ResumeValidator();
        v.Title(command.Title);
        v.TemplateKey(command.TemplateKey);
        v.Style(command.TemplateKey, command.Content?.Style);
        RequireVersion(command.Version, v);
        var json = Serialize(command.Content, v);
        if (!v.IsValid)
        {
            return ResumeResult<ResumeDetail>.Invalid(v);
        }

        if (resume.Version != command.Version)
        {
            return ResumeResult<ResumeDetail>.Conflict(resume.Version);
        }

        resume.Update(command.Title!, command.TemplateKey!, json, command.Content!.SchemaVersion, Now);
        return await SaveAsync(resume, ct);
    }

    public async Task<ResumeResult<ResumeDetail>> RenameAsync(Guid userId, Guid id, RenameResumeCommand command, CancellationToken ct = default)
    {
        var resume = await resumes.FindAsync(userId, id, ct);
        if (resume is null)
        {
            return ResumeResult<ResumeDetail>.NotFound();
        }

        var v = new ResumeValidator();
        v.Title(command.Title);
        RequireVersion(command.Version, v);
        if (!v.IsValid)
        {
            return ResumeResult<ResumeDetail>.Invalid(v);
        }

        if (resume.Version != command.Version)
        {
            return ResumeResult<ResumeDetail>.Conflict(resume.Version);
        }

        resume.Rename(command.Title!, Now);
        return await SaveAsync(resume, ct);
    }

    public async Task<ResumeResult<ResumeDetail>> DuplicateAsync(Guid userId, Guid id, DuplicateResumeCommand? command, CancellationToken ct = default)
    {
        var source = await resumes.FindAsync(userId, id, ct);
        if (source is null)
        {
            return ResumeResult<ResumeDetail>.NotFound();
        }

        var title = command?.Title ?? CopyTitle(source.Title);
        var v = new ResumeValidator();
        v.Title(title);
        if (!v.IsValid)
        {
            return ResumeResult<ResumeDetail>.Invalid(v);
        }

        if (await resumes.CountAsync(userId, ct) >= ResumeLimits.MaxResumesPerUser)
        {
            return ResumeResult<ResumeDetail>.LimitReached();
        }

        var copy = source.Duplicate(title, Now);
        resumes.Add(copy);
        await resumes.TrySaveAsync(ct);
        return ResumeResult<ResumeDetail>.Ok(ToDetail(copy));
    }

    public async Task<ResumeResult<bool>> DeleteAsync(Guid userId, Guid id, int? version, CancellationToken ct = default)
    {
        var resume = await resumes.FindAsync(userId, id, ct);
        if (resume is null)
        {
            return ResumeResult<bool>.NotFound();
        }

        var v = new ResumeValidator();
        RequireVersion(version, v);
        if (!v.IsValid)
        {
            return ResumeResult<bool>.Invalid(v);
        }

        if (resume.Version != version)
        {
            return ResumeResult<bool>.Conflict(resume.Version);
        }

        resumes.Remove(resume);
        return await resumes.TrySaveAsync(ct) ? ResumeResult<bool>.Ok(true) : ResumeResult<bool>.Conflict(null);
    }

    private async Task<ResumeResult<ResumeDetail>> SaveAsync(Resume resume, CancellationToken ct) =>
        await resumes.TrySaveAsync(ct)
            ? ResumeResult<ResumeDetail>.Ok(ToDetail(resume))
            : ResumeResult<ResumeDetail>.Conflict(null);

    private static void RequireVersion(int? version, ResumeValidator v)
    {
        if (version is null or < 1)
        {
            v.Add("version", "Send the version of the resume you last read.");
        }
    }

    private static string Serialize(ResumeContent? content, ResumeValidator v)
    {
        v.Content(content);
        if (!v.IsValid)
        {
            return "";
        }

        var json = JsonSerializer.Serialize(content, Json);
        if (Encoding.UTF8.GetByteCount(json) > ResumeLimits.MaxContentBytes)
        {
            v.Add("content", $"Resume content must be at most {ResumeLimits.MaxContentBytes / 1024} KB.");
        }

        return json;
    }

    private static string CopyTitle(string title)
    {
        const string suffix = " (copy)";
        var max = Resume.TitleMaxLength - suffix.Length;
        return (title.Length > max ? title[..max].TrimEnd() : title) + suffix;
    }

    private static ResumeDetail ToDetail(Resume r) => new(
        r.Id,
        r.Title,
        r.TemplateKey,
        r.Version,
        r.CreatedAtUtc,
        r.UpdatedAtUtc,
        JsonSerializer.Deserialize<ResumeContent>(r.ContentJson, Json)!);
}
