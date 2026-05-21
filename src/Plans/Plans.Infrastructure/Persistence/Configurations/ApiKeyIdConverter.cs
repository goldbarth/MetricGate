using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Plans.Domain.ApiKeys;

namespace Plans.Infrastructure.Persistence.Configurations;

internal sealed class ApiKeyIdConverter() : ValueConverter<ApiKeyId, Guid>(
    id => id.Value,
    value => new ApiKeyId(value));
