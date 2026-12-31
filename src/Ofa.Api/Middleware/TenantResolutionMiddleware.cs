using System.Security.Claims;
using Ofa.Application.Abstractions;
using Ofa.Infrastructure;

namespace Ofa.Api.Middleware;

/// <summary>
/// Resolves tenant key, branch/godown context, and tenant DB connection string asynchronously per request.
/// </summary>
public sealed class TenantResolutionMiddleware
{
    private readonly RequestDelegate _next;

    public TenantResolutionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(
        HttpContext context,
        TenantResolutionState state,
        ITenantConnectionResolver connectionResolver)
    {
        var headerTenant = context.Request.Headers["X-Tenant-Key"].FirstOrDefault();
        var claimTenant = context.User.FindFirst("tenant_key")?.Value;
        var isSuperAdmin = string.Equals(context.User.FindFirst("is_super_admin")?.Value, "true", StringComparison.OrdinalIgnoreCase);

        if (context.User.Identity?.IsAuthenticated == true &&
            !isSuperAdmin &&
            !string.IsNullOrWhiteSpace(headerTenant) &&
            !string.Equals(headerTenant, claimTenant, StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new
            {
                success = false,
                message = "Tenant header mismatch against authenticated token.",
                errorCode = "FORBIDDEN"
            });
            return;
        }

        state.TenantKey = (headerTenant ?? claimTenant)?.Trim().ToLowerInvariant();
        state.IsSuperAdmin = isSuperAdmin;

        if (long.TryParse(context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var uid))
            state.UserId = uid;
        if (long.TryParse(context.Request.Headers["X-Branch-Id"].FirstOrDefault(), out var bid))
            state.BranchId = bid;
        if (long.TryParse(context.Request.Headers["X-Godown-Id"].FirstOrDefault(), out var gid))
            state.GodownId = gid;

        if (!string.IsNullOrWhiteSpace(state.TenantKey) && !string.Equals(state.TenantKey, "superadmin", StringComparison.OrdinalIgnoreCase))
        {
            state.ResolvedConnectionString = await connectionResolver.ResolveConnectionStringAsync(state.TenantKey, context.RequestAborted);
        }

        await _next(context);
    }
}
