using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Plans.Infrastructure.Persistence;

public class PlansDbContextFactory : IDesignTimeDbContextFactory<PlansDbContext>
{
    public PlansDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__PlansDb")
            ?? "Host=localhost;Port=5432;Database=plans;Username=plans;Password=plans_secret";

        var options = new DbContextOptionsBuilder<PlansDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new PlansDbContext(options);
    }
}
