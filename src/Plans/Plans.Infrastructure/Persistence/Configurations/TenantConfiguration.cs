using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Plans.Domain.Tenants;

namespace Plans.Infrastructure.Persistence.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        // 
        builder.ToTable("Tenants", t => t.HasCheckConstraint(
            "chk_root_has_no_parent",                                      
            "\"Type\" <> 0 OR \"ParentId\" IS NULL"
        ));
        
        builder.HasKey(t => t.Id);
        
        builder.Property(t => t.Id)
            .HasConversion(new TenantIdConverter())
            .ValueGeneratedNever();
        
        builder.Property(t => t.ParentId)
            .HasConversion(new TenantIdConverter())
            .IsRequired(false);
        
        builder.Property(t => t.Type)
            .IsRequired();
        
        builder.Property(t => t.Name)
            .IsRequired().HasMaxLength(255);
        
        builder.Property(t => t.CreatedAt)
            .IsRequired();

        builder.HasIndex(t => t.ParentId);
    }
}