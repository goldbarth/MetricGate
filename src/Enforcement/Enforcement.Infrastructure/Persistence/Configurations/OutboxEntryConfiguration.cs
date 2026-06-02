using Enforcement.Domain.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Enforcement.Infrastructure.Persistence.Configurations;

internal sealed class OutboxEntryConfiguration : IEntityTypeConfiguration<OutboxEntry>
{
    public void Configure(EntityTypeBuilder<OutboxEntry> builder)
    {
        builder.ToTable("OutboxEntries");

        builder.HasKey(e => e.Id);

        builder.Property(e => e.Id)
            .ValueGeneratedNever();

        builder.Property(e => e.EventType)
            .IsRequired()
            .HasMaxLength(256);

        builder.Property(e => e.Payload)
            .IsRequired();

        builder.Property(e => e.Status)
            .IsRequired();

        builder.Property(e => e.CreatedAt)
            .IsRequired();

        builder.Property(e => e.PartitionKey)
            .HasMaxLength(256)
            .IsRequired(false);

        builder.Property(e => e.TraceParent)
            .HasMaxLength(64)
            .IsRequired(false);

        builder.Property(e => e.LockedAt)
            .IsRequired(false);

        builder.Property(e => e.ProcessedAt)
            .IsRequired(false);

        builder.HasIndex(e => new { e.Status, e.CreatedAt });
    }
}
