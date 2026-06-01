using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Usage.Domain.Events;

namespace Usage.Infrastructure.Persistence.Configurations;

internal sealed class UsageEventConfiguration : IEntityTypeConfiguration<UsageEvent>
{
    public void Configure(EntityTypeBuilder<UsageEvent> builder)
    {
        builder.ToTable("UsageEvents");

        // Timestamp is the monthly range partition key, so PostgreSQL requires it
        // in the primary key and in every unique index on the partitioned table.
        builder.HasKey(e => new { e.Id, e.Timestamp });

        builder.Property(e => e.Id)
            .ValueGeneratedNever();

        builder.Property(e => e.EventId)
            .IsRequired();

        builder.Property(e => e.TenantId)
            .IsRequired();

        builder.Property(e => e.ApiKeyId)
            .IsRequired();

        builder.Property(e => e.Timestamp)
            .IsRequired();

        builder.Property(e => e.Endpoint)
            .HasMaxLength(2048)
            .IsRequired(false);

        builder.Property(e => e.Allowed)
            .IsRequired();

        builder.Property(e => e.ResponseTimeMs)
            .IsRequired(false);

        // Idempotency key for #46 (ON CONFLICT). Includes the partition key as
        // required for unique constraints on a partitioned table.
        builder.HasIndex(e => new { e.EventId, e.Timestamp })
            .IsUnique();

        // Supports tenant-scoped aggregation and reporting queries (#47).
        builder.HasIndex(e => new { e.TenantId, e.Timestamp });
    }
}
