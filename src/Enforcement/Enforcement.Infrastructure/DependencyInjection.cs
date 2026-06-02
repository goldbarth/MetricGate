using Enforcement.Application.Check;
using Enforcement.Application.Events;
using Enforcement.Application.Invalidation;
using Enforcement.Application.Messaging;
using Enforcement.Application.Quota;
using Enforcement.Application.RateLimit;
using Enforcement.Application.Tenants;
using Enforcement.Domain.Outbox;
using Enforcement.Infrastructure.Check;
using Enforcement.Infrastructure.Events;
using Enforcement.Infrastructure.Invalidation;
using Enforcement.Infrastructure.Messaging;
using Enforcement.Infrastructure.Persistence;
using Enforcement.Infrastructure.Persistence.Repositories;
using Enforcement.Infrastructure.Quota;
using Enforcement.Infrastructure.RateLimit;
using Enforcement.Infrastructure.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using StackExchange.Redis;

namespace Enforcement.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<EnforcementDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString("EnforcementDb")));

        services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            // AbortOnConnectFail=false: connect in the background and keep retrying instead
            // of throwing at startup when Redis is briefly unavailable. The service must boot
            // even with Redis down so the health check can report it as Degraded (and the
            // hot path degrades to direct Plans calls) rather than crash-looping.
            var options = ConfigurationOptions.Parse(configuration.GetConnectionString("Redis")!);
            options.AbortOnConnectFail = false;
            return ConnectionMultiplexer.Connect(options);
        });

        services.AddSingleton<InternalJwtGenerator>();

        var plansOptions = new PlansClientOptions();
        configuration.GetSection("PlansClient").Bind(plansOptions);

        services.AddHttpClient<IPlansClient, PlansHttpClient>(client =>
                client.BaseAddress = new Uri(plansOptions.BaseUrl))
            .AddStandardResilienceHandler()
            .Configure(opts =>
            {
                opts.AttemptTimeout.Timeout = TimeSpan.FromMilliseconds(plansOptions.TimeoutMs);
                opts.TotalRequestTimeout.Timeout = TimeSpan.FromMilliseconds(plansOptions.TimeoutMs * 3);
                opts.Retry.MaxRetryAttempts = 1;
                opts.Retry.Delay = TimeSpan.FromMilliseconds(plansOptions.RetryDelayMs);
                opts.Retry.BackoffType = Polly.DelayBackoffType.Constant;
                opts.Retry.UseJitter = false;
                opts.CircuitBreaker.MinimumThroughput = plansOptions.CircuitBreakerThreshold;
                opts.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(plansOptions.CircuitBreakerBreakDurationSeconds);
            });

        services.AddOptions<KafkaOptions>()
            .Bind(configuration.GetSection("Kafka"));

        services.AddSingleton<IKafkaProducer, KafkaProducer>();
        services.AddScoped<IOutboxRepository, OutboxRepository>();
        services.AddScoped<UsageEventOutboxPublisher>();
        services.AddHostedService<UsageEventOutboxWorker>();

        services.AddScoped<IKeyResolutionService, RedisKeyResolutionService>();
        services.AddScoped<IQuotaCounter, RedisQuotaCounter>();
        services.AddSingleton<IRateLimiter, RedisRateLimiter>();
        services.AddScoped<IUsageEventPublisher, OutboxUsageEventPublisher>();

        services.AddScoped<ITenantHierarchyCache, RedisTenantHierarchyCache>();
        services.AddScoped<IPlansHierarchyClient, PlansHierarchyHttpClient>();

        services.AddSingleton<IInvalidationHandler, PlanUpdatedHandler>();
        services.AddSingleton<IInvalidationHandler, ApiKeyRevokedHandler>();
        services.AddSingleton<IInvalidationHandler, TenantHierarchyChangedHandler>();
        services.AddHostedService<InvalidationSubscriber>();

        services.AddOptions<PlansChangesOptions>()
            .Bind(configuration.GetSection("PlansChanges"));
        services.AddHostedService<PlansChangesInvalidationBridge>();

        return services;
    }
}
