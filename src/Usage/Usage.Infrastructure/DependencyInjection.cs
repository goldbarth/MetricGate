using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Usage.Application.Messaging;
using Usage.Application.Partitioning;
using Usage.Infrastructure.Messaging;
using Usage.Infrastructure.Persistence;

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

        services.AddHostedService<UsageEventConsumer>();

        services.Configure<PartitionMaintenanceOptions>(opts => configuration.GetSection("Partitioning").Bind(opts));
        services.AddScoped<IUsagePartitionManager, UsagePartitionManager>();
        services.AddHostedService<PartitionMaintenanceWorker>();

        return services;
    }
}
