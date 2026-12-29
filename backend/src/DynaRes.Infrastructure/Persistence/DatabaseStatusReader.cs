using System.Data.Common;
using DynaRes.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace DynaRes.Infrastructure.Persistence;

internal sealed class DatabaseStatusReader(AppDbContext db) : IDatabaseStatus
{
    public async Task<DatabaseStatus> GetAsync(CancellationToken cancellationToken = default)
    {
        if (!await db.Database.CanConnectAsync(cancellationToken))
        {
            return new DatabaseStatus(false, null, 0);
        }

        try
        {
            var applied = (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
            var pending = db.Database.GetMigrations().Except(applied).Count();
            return new DatabaseStatus(true, applied.LastOrDefault(), pending);
        }
        catch (DbException)
        {
            return new DatabaseStatus(false, null, 0);
        }
    }
}
