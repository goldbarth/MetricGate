using Microsoft.EntityFrameworkCore;

namespace Usage.Infrastructure.Persistence;

public sealed class UsageDbContext(DbContextOptions<UsageDbContext> options)
    : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
    }
}
