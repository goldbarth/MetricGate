using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Usage.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // The IUsageEventHandler implementation lives in Infrastructure (it needs the
        // DbContext) and is registered there.
        return services;
    }
}
