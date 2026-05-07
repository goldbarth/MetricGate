using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Plans.Domain.Plans;

namespace Plans.Infrastructure.Persistence.Configurations;

internal sealed class TenantPlanAssignmentIdConverter() : ValueConverter<TenantPlanAssignmentId, Guid>(
    id => id.Value,
    value => new TenantPlanAssignmentId(value));
