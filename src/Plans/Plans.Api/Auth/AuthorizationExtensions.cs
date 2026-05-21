using Microsoft.AspNetCore.Authorization;

namespace Plans.Api.Auth;

internal static class AuthorizationExtensions
{
    internal static IServiceCollection AddMetricGatePolicies(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build();

            options.AddPolicy(Policies.RootAdminOnly, policy =>
                policy.RequireRole(Roles.RootAdmin));

            options.AddPolicy(Policies.ResellerOrAbove, policy =>
                policy.RequireRole(Roles.RootAdmin, Roles.ResellerAdmin));

            options.AddPolicy(Policies.TenantAdmin, policy =>
                policy.RequireRole(Roles.RootAdmin, Roles.ResellerAdmin, Roles.CustomerAdmin));
        });

        return services;
    }

    internal static IServiceCollection AddTenantSubtreeHandler(this IServiceCollection services)
    {
        services.AddScoped<IAuthorizationHandler, TenantSubtreeAuthorizationHandler>();
        return services;
    }
}
