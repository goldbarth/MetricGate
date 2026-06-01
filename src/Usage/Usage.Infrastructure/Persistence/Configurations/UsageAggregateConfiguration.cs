using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Usage.Domain.Aggregation;

namespace Usage.Infrastructure.Persistence.Configurations;

internal sealed class UsageAggregateConfiguration : IEntityTypeConfiguration<UsageAggregate>
{
    public void Configure(EntityTypeBuilder<UsageAggregate> builder)
    {
        builder.ToTable("UsageAggregates");

        builder.HasKey(a => a.Id);

        builder.Property(a => a.Id)
            .ValueGeneratedNever();

        builder.Property(a => a.TenantId)
            .IsRequired();

        // Stored as its integer value (see AggregationGranularity).
        builder.Property(a => a.Granularity)
            .IsRequired();

        builder.Property(a => a.Period)
            .IsRequired();

        builder.Property(a => a.TotalCalls)
            .IsRequired();

        builder.Property(a => a.AllowedCalls)
            .IsRequired();

        builder.Property(a => a.DeniedCalls)
            .IsRequired();

        builder.Property(a => a.ComputedAt)
            .IsRequired();

        // Idempotency / upsert target: one aggregate per tenant, grain, and period.
        builder.HasIndex(a => new { a.TenantId, a.Granularity, a.Period })
            .IsUnique();

        // Report queries scan a tenant's aggregates over a time range (#48).
        builder.HasIndex(a => new { a.TenantId, a.Period });
    }
}
