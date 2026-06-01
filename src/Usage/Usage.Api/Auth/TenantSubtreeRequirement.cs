using Microsoft.AspNetCore.Authorization;

namespace Usage.Api.Auth;

/// <summary>
/// Requires the caller to own the requested tenant's subtree — i.e. be the tenant
/// itself or one of its ancestors (root admins bypass).
/// </summary>
internal sealed class TenantSubtreeRequirement : IAuthorizationRequirement;
