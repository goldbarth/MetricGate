using Microsoft.EntityFrameworkCore;
using Usage.Domain.Aggregation;
using Usage.Domain.Events;
using Usage.Infrastructure.Persistence.Configurations;

namespace Usage.Infrastructure.Persistence;

public sealed class UsageDbContext(DbContextOptions<UsageDbContext> options)
    : DbContext(options)
{
    public DbSet<UsageEvent> UsageEvents => Set<UsageEvent>();
    public DbSet<UsageAggregate> UsageAggregates => Set<UsageAggregate>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfiguration(new UsageEventConfiguration());
        modelBuilder.ApplyConfiguration(new UsageAggregateConfiguration());
    }
}
