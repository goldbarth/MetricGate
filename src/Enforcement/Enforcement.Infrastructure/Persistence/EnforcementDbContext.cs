using Microsoft.EntityFrameworkCore;

namespace Enforcement.Infrastructure.Persistence;

public sealed class EnforcementDbContext(DbContextOptions<EnforcementDbContext> options)
    : DbContext(options)
{
}
