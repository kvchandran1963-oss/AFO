using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Application.Settings;
using Ofa.Common.Models;
using Ofa.Domain.Entities.Master;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Api.Controllers.SuperAdmin;

[ApiController]
[Route("api/super-admin/packages")]
[Authorize(Policy = "SuperAdminOnly")]
public sealed class PackagesController : ControllerBase
{
    private readonly MasterDbContext _masterDb;
    private readonly IEntitlementsService _entitlementsService;

    public PackagesController(MasterDbContext masterDb, IEntitlementsService entitlementsService)
    {
        _masterDb = masterDb;
        _entitlementsService = entitlementsService;
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PackageDto>>>> GetAll(CancellationToken ct)
    {
        var packages = await _masterDb.Packages
            .AsNoTracking()
            .Include(p => p.Modules).ThenInclude(m => m.AppModule)
            .Include(p => p.Features)
            .Include(p => p.Limits)
            .OrderBy(p => p.MonthlyPrice)
            .ThenBy(p => p.Name)
            .ToListAsync(ct);

        var dtos = packages.Select(p =>
        {
            var modKeys = p.Modules.Where(m => m.AppModule != null).Select(m => m.AppModule!.Key).ToList();
            var enabledFeatures = p.Features.Where(f => f.IsEnabled).Select(f => f.FeatureKey).ToList();
            var cleanFeatures = enabledFeatures.Where(f => !f.StartsWith("setting.", StringComparison.OrdinalIgnoreCase)).ToList();
            var (allowedSettings, initialDefaults) = PackageTierCatalogue.ExtractSettingsPolicyFromFeatures(
                enabledFeatures,
                modKeys.ToHashSet(StringComparer.OrdinalIgnoreCase));

            return new PackageDto(
                p.Id,
                p.Code,
                p.Name,
                p.Description,
                p.Kind,
                p.MonthlyPrice,
                p.YearlyPrice,
                p.IsActive,
                modKeys,
                cleanFeatures,
                p.Limits.ToDictionary(l => l.LimitKey, l => l.MaxValue),
                allowedSettings?.OrderBy(x => x).ToList(),
                initialDefaults);
        }).ToList();

        return Ok(ApiResponse<IReadOnlyList<PackageDto>>.Ok(dtos));
    }

    [HttpGet("modules")]
    public async Task<ActionResult<ApiResponse<object>>> GetCatalogModules(CancellationToken ct)
    {
        var modules = await _masterDb.AppModules
            .AsNoTracking()
            .Include(m => m.Menus)
            .OrderBy(m => m.SortOrder)
            .Select(m => new
            {
                m.Id,
                m.Key,
                m.Name,
                m.Description,
                Menus = m.Menus.OrderBy(menu => menu.SortOrder).Select(menu => new
                {
                    menu.Id,
                    menu.Key,
                    menu.Title,
                    menu.RoutePath,
                    menu.Icon
                })
            })
            .ToListAsync(ct);

        return Ok(ApiResponse<object>.Ok(modules));
    }

    [HttpPost]
    public async Task<ActionResult<ApiResponse<object>>> Create([FromBody] CreatePackageRequest request, CancellationToken ct)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        if (await _masterDb.Packages.AnyAsync(p => p.Code == code, ct))
            return Conflict(ApiResponse<object>.Fail($"Package code '{code}' already exists.", ErrorCodes.DuplicateCode));

        var modules = await _masterDb.AppModules
            .Where(m => request.ModuleKeys.Contains(m.Key))
            .ToListAsync(ct);

        var pkg = new Package
        {
            Code = code,
            Name = request.Name.Trim(),
            Description = request.Description,
            Kind = request.Kind,
            MonthlyPrice = request.MonthlyPrice,
            YearlyPrice = request.YearlyPrice,
            IsActive = true
        };

        foreach (var mod in modules)
            pkg.Modules.Add(new PackageModule { AppModuleId = mod.Id });

        AddFeatureAndSettingRows(pkg, request.FeatureKeys, request.AllowedSettingKeys, request.InitialSettingValues);

        foreach (var limit in request.Limits)
            pkg.Limits.Add(new PackageLimit { LimitKey = limit.Key, MaxValue = limit.Value });

        _masterDb.Packages.Add(pkg);
        await _masterDb.SaveChangesAsync(ct);

        return Ok(ApiResponse<object>.Ok(new { pkg.Id, pkg.Code }, "Package created."));
    }

    [HttpPut("{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> Update(
        long id,
        [FromBody] UpdatePackageRequest request,
        CancellationToken ct)
    {
        var pkg = await _masterDb.Packages
            .Include(p => p.Modules)
            .Include(p => p.Features)
            .Include(p => p.Limits)
            .FirstOrDefaultAsync(p => p.Id == id, ct);

        if (pkg is null)
            return NotFound(ApiResponse<object>.Fail("Package not found.", ErrorCodes.NotFound));

        pkg.Name = request.Name.Trim();
        pkg.Description = request.Description;
        pkg.Kind = request.Kind;
        pkg.MonthlyPrice = request.MonthlyPrice;
        pkg.YearlyPrice = request.YearlyPrice;
        pkg.IsActive = request.IsActive;

        _masterDb.PackageModules.RemoveRange(pkg.Modules);
        _masterDb.PackageFeatures.RemoveRange(pkg.Features);
        _masterDb.PackageLimits.RemoveRange(pkg.Limits);

        var modules = await _masterDb.AppModules
            .Where(m => request.ModuleKeys.Contains(m.Key))
            .ToListAsync(ct);

        foreach (var mod in modules)
            pkg.Modules.Add(new PackageModule { PackageId = pkg.Id, AppModuleId = mod.Id });

        AddFeatureAndSettingRows(pkg, request.FeatureKeys, request.AllowedSettingKeys, request.InitialSettingValues);

        foreach (var limit in request.Limits)
            pkg.Limits.Add(new PackageLimit { PackageId = pkg.Id, LimitKey = limit.Key, MaxValue = limit.Value });

        var syncedTenants = 0;
        if (request.SyncSubscribedTenants)
        {
            var subscribedTenants = await _masterDb.TenantSubscriptions
                .Where(s => s.PackageId == pkg.Id && s.IsActive && s.Tenant != null)
                .Select(s => s.Tenant!)
                .Distinct()
                .ToListAsync(ct);

            var modSet = modules.Select(m => m.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var (allowedSet, initials) = PackageTierCatalogue.ExtractSettingsPolicyFromFeatures(
                pkg.Features.Where(f => f.IsEnabled).Select(f => f.FeatureKey),
                modSet);

            foreach (var tenant in subscribedTenants)
            {
                await SyncTenantPoliciesAsync(tenant, allowedSet, initials, ct);
                _entitlementsService.Invalidate(tenant.TenantKey);
                syncedTenants++;
            }
        }

        await _masterDb.SaveChangesAsync(ct);

        return Ok(ApiResponse<object>.Ok(
            new { pkg.Id, pkg.Code, syncedTenants },
            syncedTenants > 0
                ? $"Package updated and synced to {syncedTenants} subscribed tenant(s)."
                : "Package updated."));
    }

    private async Task SyncTenantPoliciesAsync(
        Tenant tenant,
        HashSet<string>? allowedSet,
        Dictionary<string, object?> initials,
        CancellationToken ct)
    {
        var existing = await _masterDb.TenantSettingPolicies
            .Where(p => p.TenantId == tenant.Id)
            .ToDictionaryAsync(p => p.SettingKey, StringComparer.OrdinalIgnoreCase, ct);

        foreach (var def in SettingsCatalogue.All)
        {
            var isAllowed = allowedSet is null || allowedSet.Contains(def.Key);
            string? initialJson = null;
            if (initials.TryGetValue(def.Key, out var val) && val is not null)
                initialJson = JsonSerializer.Serialize(val);

            if (existing.TryGetValue(def.Key, out var row))
            {
                row.IsAllowed = isAllowed;
                if (initialJson is not null || !isAllowed)
                    row.InitialValueJson = initialJson ?? (!isAllowed ? "false" : row.InitialValueJson);
            }
            else
            {
                _masterDb.TenantSettingPolicies.Add(new TenantSettingPolicy
                {
                    TenantId = tenant.Id,
                    SettingKey = def.Key,
                    IsAllowed = isAllowed,
                    InitialValueJson = initialJson
                });
            }
        }

        tenant.EntitlementsVersion += 1;
        tenant.SettingsVersion += 1;
    }

    private static void AddFeatureAndSettingRows(
        Package pkg,
        IReadOnlyList<string> featureKeys,
        IReadOnlyList<string>? allowedSettingKeys,
        IReadOnlyDictionary<string, object?>? initialSettingValues)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var feat in featureKeys.Where(f => !string.IsNullOrWhiteSpace(f) && !f.StartsWith("setting.", StringComparison.OrdinalIgnoreCase)))
        {
            if (seen.Add(feat))
                pkg.Features.Add(new PackageFeature { PackageId = pkg.Id, FeatureKey = feat, IsEnabled = true });
        }

        if (allowedSettingKeys is not null)
        {
            foreach (var key in allowedSettingKeys.Where(k => SettingsCatalogue.ByKey.ContainsKey(k)))
            {
                var fk = $"{PackageTierCatalogue.AllowPrefix}{key}";
                if (seen.Add(fk))
                    pkg.Features.Add(new PackageFeature { PackageId = pkg.Id, FeatureKey = fk, IsEnabled = true });
            }
        }

        if (initialSettingValues is not null)
        {
            foreach (var kv in initialSettingValues.Where(kv => SettingsCatalogue.ByKey.ContainsKey(kv.Key) && kv.Value is not null))
            {
                var raw = JsonSerializer.Serialize(kv.Value);
                if (raw.Length <= 80)
                {
                    var fk = $"{PackageTierCatalogue.DefaultPrefix}{kv.Key}={raw}";
                    if (seen.Add(fk))
                        pkg.Features.Add(new PackageFeature { PackageId = pkg.Id, FeatureKey = fk, IsEnabled = true });
                }
            }
        }
    }
}
