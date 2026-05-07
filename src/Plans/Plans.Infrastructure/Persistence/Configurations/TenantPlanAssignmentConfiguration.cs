using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Plans.Domain.Plans;

namespace Plans.Infrastructure.Persistence.Configurations;

internal sealed class TenantPlanAssignmentConfiguration : IEntityTypeConfiguration<TenantPlanAssignment>
{
    public void Configure(EntityTypeBuilder<TenantPlanAssignment> builder)
    {
        builder.ToTable("TenantPlanAssignments");

        builder.HasKey(a => a.Id);

        builder.Property(a => a.Id)
            .HasConversion(new TenantPlanAssignmentIdConverter())
            .ValueGeneratedNever();

        builder.Property(a => a.TenantId)
            .HasConversion(new TenantIdConverter())
            .IsRequired();

        builder.Property(a => a.PlanId)
            .HasConversion(new PlanIdConverter())
            .IsRequired();

        builder.Property(a => a.ValidFrom)
            .IsRequired();

        builder.Property(a => a.ValidUntil)
            .IsRequired(false);

        builder.HasOne<Domain.Tenants.Tenant>()
            .WithMany()
            .HasForeignKey(a => a.TenantId)
            .HasPrincipalKey(t => t.Id)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Plan>()
            .WithMany()
            .HasForeignKey(a => a.PlanId)
            .HasPrincipalKey(p => p.Id)
            .OnDelete(DeleteBehavior.Restrict);

        // Composite index for current-plan queries: WHERE TenantId = X ORDER BY ValidFrom DESC
        builder.HasIndex(a => new { a.TenantId, a.ValidFrom });
    }
}
