using DynaRes.Domain.Resumes;

namespace DynaRes.Application.Resumes;

/// <summary>Every lookup is scoped to the owning user.</summary>
public interface IResumeRepository
{
    Task<(IReadOnlyList<ResumeSummary> Items, int Total)> ListAsync(Guid userId, string? search, int skip, int take, CancellationToken ct);

    Task<IReadOnlyList<Resume>> ListAllAsync(Guid userId, CancellationToken ct);

    Task<int> RemoveAllAsync(Guid userId, CancellationToken ct);

    Task<int> CountAsync(Guid userId, CancellationToken ct);

    Task<Resume?> FindAsync(Guid userId, Guid id, CancellationToken ct);

    void Add(Resume resume);

    void Remove(Resume resume);

    /// <summary>Saves changes. Returns false when the resume changed since it was loaded.</summary>
    Task<bool> TrySaveAsync(CancellationToken ct);
}
