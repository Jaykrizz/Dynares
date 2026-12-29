namespace DynaRes.Application.Abstractions;

public interface IDatabaseStatus
{
    Task<DatabaseStatus> GetAsync(CancellationToken cancellationToken = default);
}

public sealed record DatabaseStatus(bool Connected, string? LatestMigration, int PendingMigrations);
