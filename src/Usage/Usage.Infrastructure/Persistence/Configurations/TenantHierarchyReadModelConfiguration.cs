using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Usage.Domain.Hierarchy;

namespace Usage.Infrastructure.Persistence.Configurations;

internal sealed class TenantHierarchyReadModelConfiguration : IEntityTypeConfiguration<TenantHierarchyReadModel>
{
    public void Configure(EntityTypeBuilder<TenantHierarchyReadModel> builder)
    {
        builder.ToTable("TenantHierarchyReadModel");

        builder.HasKey(t => t.TenantId);

        builder.Property(t => t.TenantId)
            .ValueGeneratedNever();

        builder.Property(t => t.ParentId)
            .IsRequired(false);

        builder.Property(t => t.TenantType)
            .IsRequired()
            .HasMaxLength(32);

        builder.Property(t => t.Name)
            .IsRequired()
            .HasMaxLength(256);

        builder.Property(t => t.UpdatedAt)
            .IsRequired();

        // Walks children-by-parent for recursive subtree queries.
        builder.HasIndex(t => t.ParentId);
    }
}
