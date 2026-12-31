using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Time;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Services;

public sealed class EntitlementsService : IEntitlementsService
{
    private readonly MasterDbContext _masterDb;
    private readonly IMemoryCache _cache;
    private readonly IClock _clock;

    public EntitlementsService(MasterDbContext masterDb, IMemoryCache cache, IClock clock)
    {
        _masterDb = masterDb;
        _cache = cache;
        _clock = clock;
    }

    public async Task<TenantEntitlementsDto> GetEntitlementsAsync(string tenantKey, CancellationToken ct = default)
    {
        var normalized = tenantKey.Trim().ToLowerInvariant();
        var cacheKey = $"tenant:entitlements:{normalized}";
        if (_cache.TryGetValue(cacheKey, out TenantEntitlementsDto? cached) && cached is not null)
            return cached;

        var tenant = await _masterDb.Tenants
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.TenantKey == normalized && t.Status == TenantStatus.Active, ct)
            ?? throw new UnauthorizedAccessException($"Tenant '{normalized}' is not active.");

        var now = _clock.UtcNow;
        var activePackageIds = await _masterDb.TenantSubscriptions
            .AsNoTracking()
            .Where(s => s.TenantId == tenant.Id && s.IsActive && s.StartsAtUtc <= now && (s.EndsAtUtc == null || s.EndsAtUtc >= now))
            .Select(s => s.PackageId)
            .ToListAsync(ct);

        var modules = (await _masterDb.PackageModules
            .AsNoTracking()
            .Where(pm => activePackageIds.Contains(pm.PackageId) && pm.AppModule != null && pm.AppModule.IsActive)
            .Select(pm => pm.AppModule!.Key)
            .ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var rawFeatures = await _masterDb.PackageFeatures
            .AsNoTracking()
            .Where(pf => activePackageIds.Contains(pf.PackageId) && pf.IsEnabled)
            .Select(pf => pf.FeatureKey)
            .ToListAsync(ct);

        var features = rawFeatures
            .Where(fk => !fk.StartsWith("setting.", StringComparison.OrdinalIgnoreCase))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var limits = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var pkgLimits = await _masterDb.PackageLimits
            .AsNoTracking()
            .Where(pl => activePackageIds.Contains(pl.PackageId))
            .ToListAsync(ct);

        foreach (var pl in pkgLimits)
        {
            if (!limits.TryGetValue(pl.LimitKey, out var current) || pl.MaxValue > current)
                limits[pl.LimitKey] = pl.MaxValue;
        }

        var overrides = await _masterDb.TenantEntitlementOverrides
            .AsNoTracking()
            .Where(o => o.TenantId == tenant.Id)
            .ToListAsync(ct);

        foreach (var ov in overrides)
        {
            switch (ov.OverrideType)
            {
                case "Module":
                    if (bool.TryParse(ov.Value, out var modEnabled))
                    {
                        if (modEnabled) modules.Add(ov.Key);
                        else modules.Remove(ov.Key);
                    }
                    break;
                case "Feature":
                    if (bool.TryParse(ov.Value, out var featEnabled))
                    {
                        if (featEnabled) features.Add(ov.Key);
                        else features.Remove(ov.Key);
                    }
                    break;
                case "Limit":
                    if (int.TryParse(ov.Value, out var maxVal))
                        limits[ov.Key] = maxVal;
                    break;
            }
        }

        var dto = new TenantEntitlementsDto(tenant.TenantKey, tenant.EntitlementsVersion, modules, features, limits);
        _cache.Set(cacheKey, dto, TimeSpan.FromMinutes(2));
        return dto;
    }

    public async Task<bool> HasModuleAsync(string tenantKey, string moduleKey, CancellationToken ct = default)
        => (await GetEntitlementsAsync(tenantKey, ct)).Modules.Contains(moduleKey);

    public async Task<bool> HasFeatureAsync(string tenantKey, string featureKey, CancellationToken ct = default)
        => (await GetEntitlementsAsync(tenantKey, ct)).Features.Contains(featureKey);

    public async Task EnsureLimitAsync(string tenantKey, string limitKey, int currentCount, CancellationToken ct = default)
    {
        var entitlements = await GetEntitlementsAsync(tenantKey, ct);
        if (entitlements.Limits.TryGetValue(limitKey, out var max) && currentCount >= max)
            throw new InvalidOperationException($"Package limit '{limitKey}' ({max}) reached.");
    }

    public void Invalidate(string tenantKey)
    {
        if (!string.IsNullOrWhiteSpace(tenantKey))
            _cache.Remove($"tenant:entitlements:{tenantKey.Trim().ToLowerInvariant()}");
    }
}
