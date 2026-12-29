using Microsoft.Extensions.DependencyInjection;

namespace DynaRes.Application;

public static class DependencyInjection
{
    /// <summary>Registers application use cases as features are added.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services) => services;
}
