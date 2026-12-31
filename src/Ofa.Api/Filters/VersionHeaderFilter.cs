using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Api.Filters;

/// <summary>
/// Appends X-Entitlements-Version and X-Settings-Version headers to tenant responses
/// so the Angular client automatically invalidates stale caches.
/// </summary>
public sealed class VersionHeaderFilter : IAsyncResultFilter
{
    private readonly MasterDbContext _masterDb;
    private readonly ITenantContext _tenantContext;

    public VersionHeaderFilter(MasterDbContext masterDb, ITenantContext tenantContext)
    {
        _masterDb = masterDb;
        _tenantContext = tenantContext;
    }

    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (!string.IsNullOrWhiteSpace(_tenantContext.TenantKey) &&
            !string.Equals(_tenantContext.TenantKey, "superadmin", StringComparison.OrdinalIgnoreCase))
        {
            var versions = await _masterDb.Tenants
                .AsNoTracking()
                .Where(t => t.TenantKey == _tenantContext.TenantKey)
                .Select(t => new { t.EntitlementsVersion, t.SettingsVersion, t.MastersVersion })
                .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

            if (versions is not null)
            {
                context.HttpContext.Response.Headers["X-Entitlements-Version"] = versions.EntitlementsVersion.ToString();
                context.HttpContext.Response.Headers["X-Settings-Version"] = versions.SettingsVersion.ToString();
                context.HttpContext.Response.Headers["X-Masters-Version"] = versions.MastersVersion.ToString();
            }
        }

        await next();
    }
}
