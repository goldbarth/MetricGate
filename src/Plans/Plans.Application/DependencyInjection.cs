using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plans.Application.ApiKeys;
using Plans.Application.Messaging;
using Plans.Application.Plans;
using Plans.Application.Resolution;
using Plans.Application.Tenants;

namespace Plans.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<KeyRotationOptions>(opts => configuration.GetSection("KeyRotation").Bind(opts));
        services.Configure<KafkaOptions>(opts => configuration.GetSection("Kafka").Bind(opts));

        services.AddScoped<TenantHierarchyService>();
        services.AddScoped<TenantService>();
        services.AddScoped<TenantMoveService>();
        services.AddScoped<PlanService>();
        services.AddScoped<PlanAssignmentService>();
        services.AddScoped<EffectivePlanService>();
        services.AddScoped<ApiKeyService>();
        services.AddScoped<TenantEffectivePlanResolver>();
        services.AddScoped<ApiKeyResolutionService>();

        services.AddScoped<OutboxPublisher>();
        services.AddHostedService<ApiKeyGraceRevocationWorker>();
        services.AddHostedService<OutboxPublisherWorker>();

        return services;
    }
}
