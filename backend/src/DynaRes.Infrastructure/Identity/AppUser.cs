using DynaRes.Application.Accounts;
using Microsoft.AspNetCore.Identity;

namespace DynaRes.Infrastructure.Identity;

public sealed class AppUser : IdentityUser<Guid>
{
    public AppUser() => Id = Guid.CreateVersion7();

    public string DisplayName { get; set; } = "";

    public DateTime CreatedAtUtc { get; set; }

    public UserProfile ToProfile() => new(Id, Email ?? "", DisplayName, EmailConfirmed, CreatedAtUtc);
}
