using Enforcement.Application.Check;
using Enforcement.Infrastructure.Check;
using Enforcement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Enforcement.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<EnforcementDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString("EnforcementDb")));

        services.AddScoped<IKeyResolutionService, KeyResolutionService>();

        return services;
    }
}
