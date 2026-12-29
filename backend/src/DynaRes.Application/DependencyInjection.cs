using DynaRes.Application.Resumes;
using Microsoft.Extensions.DependencyInjection;

namespace DynaRes.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ResumeService>();
        return services;
    }
}
