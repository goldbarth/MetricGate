using Enforcement.Domain.Outbox;
using Enforcement.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace Enforcement.Infrastructure.Persistence;

public sealed class EnforcementDbContext(DbContextOptions<EnforcementDbContext> options)
    : DbContext(options)
{
    public DbSet<OutboxEntry> OutboxEntries => Set<OutboxEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new OutboxEntryConfiguration());
    }
}
