using DynaRes.Application.Accounts;
using DynaRes.Application.Exports;
using DynaRes.Application.Resumes;
using Microsoft.Extensions.DependencyInjection;

namespace DynaRes.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ResumeService>();
        services.AddScoped<ResumeExportService>();
        services.AddScoped<AccountDataService>();
        return services;
    }
}
