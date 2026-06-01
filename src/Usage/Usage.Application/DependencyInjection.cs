using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Usage.Application.Events;

namespace Usage.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Scoped: the consumer resolves a fresh scope per message so the #46 DB
        // handler can take a scoped DbContext. The current logging stub is stateless.
        services.AddScoped<IUsageEventHandler, LoggingUsageEventHandler>();

        return services;
    }
}
