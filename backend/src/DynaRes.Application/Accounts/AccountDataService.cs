using DynaRes.Application.Resumes;

namespace DynaRes.Application.Accounts;

/// <summary>Everything DynaRes stores about a user, without passwords or session tokens.</summary>
public sealed record AccountDataExport(int FormatVersion, DateTime ExportedAtUtc, UserProfile Account, IReadOnlyList<ResumeDetail> Resumes);

public sealed class AccountDataService(IAccountService accounts, ResumeService resumes, TimeProvider clock)
{
    public async Task<AccountDataExport?> ExportAsync(Guid userId, CancellationToken ct = default)
    {
        var profile = await accounts.GetProfileAsync(userId, ct);
        return profile is null
            ? null
            : new AccountDataExport(1, clock.GetUtcNow().UtcDateTime, profile, await resumes.ListAllAsync(userId, ct));
    }

    /// <summary>Deletes all of the user's resumes and keeps the account.</summary>
    public async Task<AuthResult<int>> DeleteResumesAsync(Guid userId, string password, CancellationToken ct = default)
    {
        var confirmed = await accounts.ConfirmPasswordAsync(userId, password, ct);
        if (!confirmed.Succeeded)
        {
            return AuthResult<int>.Fail(confirmed.Error, [.. confirmed.Messages ?? []]);
        }

        return AuthResult<int>.Ok(await resumes.DeleteAllAsync(userId, ct));
    }
}
