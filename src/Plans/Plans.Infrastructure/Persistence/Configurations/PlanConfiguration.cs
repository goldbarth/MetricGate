using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Plans.Domain.Plans;

namespace Plans.Infrastructure.Persistence.Configurations;

internal sealed class PlanConfiguration : IEntityTypeConfiguration<Plan>
{
    public void Configure(EntityTypeBuilder<Plan> builder)
    {
        builder.ToTable("Plans");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Id)
            .HasConversion(new PlanIdConverter())
            .ValueGeneratedNever();

        builder.Property(p => p.OwnerTenantId)
            .HasConversion(new TenantIdConverter())
            .IsRequired();

        builder.Property(p => p.Name)
            .IsRequired()
            .HasMaxLength(255);

        builder.Property(p => p.MonthlyQuota)
            .IsRequired();

        builder.Property(p => p.RateLimitCapacity)
            .IsRequired();

        builder.Property(p => p.RefillRatePerSecond)
            .IsRequired()
            .HasPrecision(18, 4);

        builder.HasOne<Domain.Tenants.Tenant>()
            .WithMany()
            .HasForeignKey(p => p.OwnerTenantId)
            .HasPrincipalKey(t => t.Id)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => p.OwnerTenantId);
    }
}
