using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Plans.Domain.Plans;

namespace Plans.Infrastructure.Persistence.Configurations;

internal sealed class PlanIdConverter() : ValueConverter<PlanId, Guid>(
    id => id.Value,
    value => new PlanId(value));
