using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Usage.Application.Aggregation;
using Usage.Application.Events;
using Usage.Application.Hierarchy;
using Usage.Application.Messaging;
using Usage.Application.Partitioning;
using Usage.Application.Reports;
using Usage.Infrastructure.Aggregation;
using Usage.Infrastructure.Events;
using Usage.Infrastructure.Hierarchy;
using Usage.Infrastructure.Messaging;
using Usage.Infrastructure.Persistence;
using Usage.Infrastructure.Reports;

namespace Usage.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<UsageDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString("UsageDb")));

        services.Configure<KafkaConsumerOptions>(opts => configuration.GetSection("Kafka").Bind(opts));

        // Scoped: the consumer resolves a fresh scope per message so the handler
        // gets a scoped DbContext.
        services.AddScoped<IUsageEventHandler, PersistingUsageEventHandler>();
        services.AddSingleton<ConsumerHeartbeat>();
        services.AddHostedService<UsageEventConsumer>();

        services.Configure<PartitionMaintenanceOptions>(opts => configuration.GetSection("Partitioning").Bind(opts));
        services.AddScoped<IUsagePartitionManager, UsagePartitionManager>();
        services.AddHostedService<PartitionMaintenanceWorker>();

        services.Configure<AggregationOptions>(opts => configuration.GetSection("Aggregation").Bind(opts));
        services.AddScoped<IUsageAggregationService, UsageAggregationService>();
        services.AddHostedService<UsageAggregationWorker>();

        services.Configure<PlansChangesOptions>(opts => configuration.GetSection("PlansChanges").Bind(opts));
        services.AddScoped<ITenantHierarchyProjection, TenantHierarchyProjection>();
        services.AddScoped<ITenantHierarchyQuery, TenantHierarchyQuery>();
        services.AddHostedService<PlansChangesConsumer>();

        services.AddScoped<IUsageReportQuery, UsageReportQuery>();

        return services;
    }
}
