using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plans.Application.Messaging;
using Plans.Domain.ApiKeys;
using Plans.Domain.Outbox;
using Plans.Domain.Plans;
using Plans.Domain.Tenants;

using Plans.Infrastructure.Messaging;
using Plans.Infrastructure.Persistence;
using Plans.Infrastructure.Persistence.Repositories;

namespace Plans.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<PlansDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString("PlansDb")));

        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<IPlanRepository, PlanRepository>();
        services.AddScoped<ITenantPlanAssignmentRepository, TenantPlanAssignmentRepository>();
        services.AddScoped<IApiKeyRepository, ApiKeyRepository>();
        services.AddScoped<IOutboxRepository, OutboxRepository>();

        services.AddSingleton<IKafkaProducer, KafkaProducer>();

        return services;
    }
}
