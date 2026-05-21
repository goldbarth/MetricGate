using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Plans.Domain.ApiKeys;

namespace Plans.Infrastructure.Persistence.Configurations;

internal sealed class ApiKeyConfiguration : IEntityTypeConfiguration<ApiKey>
{
    public void Configure(EntityTypeBuilder<ApiKey> builder)
    {
        builder.ToTable("ApiKeys");

        builder.HasKey(k => k.Id);

        builder.Property(k => k.Id)
            .HasConversion(new ApiKeyIdConverter())
            .ValueGeneratedNever();

        builder.Property(k => k.TenantId)
            .HasConversion(new TenantIdConverter())
            .IsRequired();

        builder.Property(k => k.KeyHash)
            .IsRequired()
            .HasMaxLength(64);

        builder.Property(k => k.Scopes)
            .IsRequired();

        builder.Property(k => k.CreatedAt)
            .IsRequired();

        builder.Property(k => k.ExpiresAt)
            .IsRequired(false);

        builder.Property(k => k.RevokedAt)
            .IsRequired(false);

        builder.Property(k => k.SupersededBy)
            .HasConversion(new ApiKeyIdConverter())
            .IsRequired(false);

        builder.Property(k => k.GraceExpiresAt)
            .IsRequired(false);

        builder.HasOne<Domain.Tenants.Tenant>()
            .WithMany()
            .HasForeignKey(k => k.TenantId)
            .HasPrincipalKey(t => t.Id)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(k => k.KeyHash)
            .IsUnique();

        builder.HasIndex(k => k.TenantId);
    }
}
