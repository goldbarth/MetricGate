using Microsoft.Extensions.DependencyInjection;
using Plans.Application.Plans;
using Plans.Application.Tenants;

namespace Plans.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<TenantHierarchyService>();
        services.AddScoped<TenantService>();
        services.AddScoped<TenantMoveService>();
        services.AddScoped<PlanService>();
        services.AddScoped<PlanAssignmentService>();

        return services;
    }
}
