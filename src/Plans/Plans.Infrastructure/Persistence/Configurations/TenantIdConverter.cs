using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Plans.Domain.Tenants;

namespace Plans.Infrastructure.Persistence.Configurations;

internal sealed class TenantIdConverter() : ValueConverter<TenantId, Guid>(
    id => id.Value,
    value => new TenantId(value));
