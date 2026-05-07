using Microsoft.Extensions.DependencyInjection;
using Plans.Application.Tenants;

namespace Plans.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<TenantHierarchyService>();

        return services;
    }
}
