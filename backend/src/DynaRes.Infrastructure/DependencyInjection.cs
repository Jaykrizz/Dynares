using DynaRes.Application.Abstractions;
using DynaRes.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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
