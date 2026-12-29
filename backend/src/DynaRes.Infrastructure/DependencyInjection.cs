using DynaRes.Application.Abstractions;
using DynaRes.Application.Accounts;
using DynaRes.Application.Exports;
using DynaRes.Application.Resumes;
using DynaRes.Infrastructure.Email;
using DynaRes.Infrastructure.Exports;
using DynaRes.Infrastructure.Identity;
using DynaRes.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace DynaRes.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "Default";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var serverVersion = new MySqlServerVersion(Version.Parse(configuration["Database:ServerVersion"] ?? "8.0.36"));

        services.AddDbContext<AppDbContext>(options =>
        {
            var connectionString = GetConnectionString(configuration);
            options.UseMySql(connectionString, serverVersion);
        });

        services.AddScoped<IDatabaseStatus, DatabaseStatusReader>();
        services.AddScoped<IResumeRepository, ResumeRepository>();
        services.AddSingleton<IResumeExporter, DocxExporter>();
        services.AddSingleton<IResumeExporter, PdfExporter>();
        services.AddSingleton(TimeProvider.System);

        services.AddDataProtection()
            .SetApplicationName("DynaRes")
            .PersistKeysToDbContext<AppDbContext>();

        services.AddIdentityCore<AppUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.User.AllowedUserNameCharacters = "";
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Lockout.AllowedForNewUsers = true;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(2));
        services.Configure<AuthOptions>(configuration.GetSection(AuthOptions.Section));
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.Section));

        services.AddScoped<TokenService>();
        services.AddScoped<AuthService>();
        services.AddScoped<IAuthService>(sp => sp.GetRequiredService<AuthService>());
        services.AddScoped<IAccountService>(sp => sp.GetRequiredService<AuthService>());

        services.AddSingleton<FileEmailSender>();
        services.AddSingleton<SmtpEmailSender>();
        services.AddSingleton<IEmailSender>(sp =>
        {
            var provider = sp.GetRequiredService<IOptions<EmailOptions>>().Value.Provider;
            return provider.Equals("Smtp", StringComparison.OrdinalIgnoreCase)
                ? sp.GetRequiredService<SmtpEmailSender>()
                : sp.GetRequiredService<FileEmailSender>();
        });

        return services;
    }

    public static string GetConnectionString(IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Missing connection string 'ConnectionStrings:{ConnectionStringName}'. " +
                $"Set it with 'dotnet user-secrets' locally or the 'ConnectionStrings__{ConnectionStringName}' environment variable.");
        }

        return connectionString;
    }
}
