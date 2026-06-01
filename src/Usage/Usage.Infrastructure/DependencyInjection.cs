using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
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

        return services;
    }
}
