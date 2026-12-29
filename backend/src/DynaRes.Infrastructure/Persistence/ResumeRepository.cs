using DynaRes.Application.Resumes;
using DynaRes.Domain.Resumes;
using DynaRes.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DynaRes.Infrastructure.Persistence;

internal sealed class ResumeConfiguration : IEntityTypeConfiguration<Resume>
{
    public void Configure(EntityTypeBuilder<Resume> builder)
    {
        builder.ToTable("Resumes");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Title).HasMaxLength(Resume.TitleMaxLength).IsRequired();
        builder.Property(r => r.TemplateKey).HasMaxLength(Resume.TemplateKeyMaxLength).IsRequired();
        builder.Property(r => r.ContentJson).HasColumnName("Content").HasColumnType("json").IsRequired();
        builder.Property(r => r.Version).IsConcurrencyToken();
        builder.HasIndex(r => new { r.UserId, r.UpdatedAtUtc });
        builder.HasOne<AppUser>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ResumeRepository(AppDbContext db) : IResumeRepository
{
    private IQueryable<Resume> Owned(Guid userId) => db.Resumes.Where(r => r.UserId == userId);

    public async Task<(IReadOnlyList<ResumeSummary> Items, int Total)> ListAsync(
        Guid userId, string? search, int skip, int take, CancellationToken ct)
    {
        var query = Owned(userId).AsNoTracking();
        if (search is not null)
        {
            query = query.Where(r => r.Title.Contains(search));
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(r => r.UpdatedAtUtc)
            .ThenByDescending(r => r.Id)
            .Skip(skip)
            .Take(take)
            .Select(r => new ResumeSummary(r.Id, r.Title, r.TemplateKey, r.Version, r.CreatedAtUtc, r.UpdatedAtUtc))
            .ToListAsync(ct);
        return (items, total);
    }

    public async Task<IReadOnlyList<Resume>> ListAllAsync(Guid userId, CancellationToken ct) =>
        await Owned(userId).AsNoTracking().OrderByDescending(r => r.UpdatedAtUtc).ThenByDescending(r => r.Id).ToListAsync(ct);

    public Task<int> RemoveAllAsync(Guid userId, CancellationToken ct) => Owned(userId).ExecuteDeleteAsync(ct);

    public Task<int> CountAsync(Guid userId, CancellationToken ct) => Owned(userId).CountAsync(ct);

    public Task<Resume?> FindAsync(Guid userId, Guid id, CancellationToken ct) =>
        Owned(userId).FirstOrDefaultAsync(r => r.Id == id, ct);

    public void Add(Resume resume) => db.Resumes.Add(resume);

    public void Remove(Resume resume) => db.Resumes.Remove(resume);

    public async Task<bool> TrySaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
