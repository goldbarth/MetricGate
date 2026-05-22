using Enforcement.Application.Check;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Enforcement.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<PlansClientOptions>(opts => configuration.GetSection("PlansClient").Bind(opts));
        services.AddScoped<CheckService>();

        return services;
    }
}
