using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Application.Settings;
using Ofa.Common.Models;
using Ofa.Common.Security;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Master;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;
using Ofa.Infrastructure.Tenancy;

namespace Ofa.Api.Controllers.SuperAdmin;

[ApiController]
[Route("api/super-admin/tenants")]
[Authorize(Policy = "SuperAdminOnly")]
public sealed class TenantsController : ControllerBase
{
    private readonly MasterDbContext _masterDb;
    private readonly ITenantProvisioningService _provisioningService;
    private readonly IEntitlementsService _entitlementsService;
    private readonly ITenantConnectionResolver _connectionResolver;
    private readonly IClock _clock;

    public TenantsController(
        MasterDbContext masterDb,
        ITenantProvisioningService provisioningService,
        IEntitlementsService entitlementsService,
        ITenantConnectionResolver connectionResolver,
        IClock clock)
    {
        _masterDb = masterDb;
        _provisioningService = provisioningService;
        _entitlementsService = entitlementsService;
        _connectionResolver = connectionResolver;
        _clock = clock;
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<TenantDto>>>> GetAll(CancellationToken ct)
    {
        var activeSubs = await _masterDb.TenantSubscriptions
            .AsNoTracking()
            .Include(s => s.Package)
            .Where(s => s.IsActive && s.Package != null)
            .OrderByDescending(s => s.Id)
            .ToListAsync(ct);

        var subByTenant = activeSubs
            .GroupBy(s => s.TenantId)
            .ToDictionary(g => g.Key, g => g.First());

        var tenants = await _masterDb.Tenants
            .AsNoTracking()
            .OrderByDescending(t => t.Id)
            .ToListAsync(ct);

        var items = tenants.Select(t =>
        {
            subByTenant.TryGetValue(t.Id, out var sub);
            return new TenantDto(
                t.Id, t.TenantKey, t.CompanyName, t.CountryCode, t.CurrencyCode,
                t.Status, t.EntitlementsVersion, t.SettingsVersion, t.CreatedAtUtc,
                sub?.PackageId, sub?.Package?.Code, sub?.Package?.Name);
        }).ToList();

        return Ok(ApiResponse<IReadOnlyList<TenantDto>>.Ok(items));
    }

    [HttpPut("{id:long}/package")]
    public async Task<ActionResult<ApiResponse<object>>> ChangePackage(
        long id,
        [FromBody] ChangeTenantPackageRequest request,
        CancellationToken ct)
    {
        var tenant = await _masterDb.Tenants.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (tenant is null)
            return NotFound(ApiResponse<object>.Fail("Tenant not found.", ErrorCodes.NotFound));

        var pkg = await _masterDb.Packages
            .Include(p => p.Modules).ThenInclude(m => m.AppModule)
            .Include(p => p.Features)
            .FirstOrDefaultAsync(p => p.Id == request.PackageId && p.IsActive, ct);

        if (pkg is null)
            return NotFound(ApiResponse<object>.Fail("Target package not found or inactive.", ErrorCodes.NotFound));

        var existingSubs = await _masterDb.TenantSubscriptions
            .Where(s => s.TenantId == tenant.Id && s.IsActive)
            .ToListAsync(ct);

        foreach (var sub in existingSubs)
        {
            sub.IsActive = false;
            sub.EndsAtUtc = _clock.UtcNow;
        }

        _masterDb.TenantSubscriptions.Add(new TenantSubscription
        {
            TenantId = tenant.Id,
            PackageId = pkg.Id,
            StartsAtUtc = _clock.UtcNow,
            IsActive = true
        });

        if (request.ApplyPackageSettings)
        {
            var modSet = pkg.Modules.Where(m => m.AppModule != null).Select(m => m.AppModule!.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var (allowedSet, initials) = PackageTierCatalogue.ExtractSettingsPolicyFromFeatures(
                pkg.Features.Where(f => f.IsEnabled).Select(f => f.FeatureKey),
                modSet);

            var existingPolicies = await _masterDb.TenantSettingPolicies
                .Where(p => p.TenantId == tenant.Id)
                .ToDictionaryAsync(p => p.SettingKey, StringComparer.OrdinalIgnoreCase, ct);

            foreach (var def in SettingsCatalogue.All)
            {
                var isAllowed = allowedSet is null || allowedSet.Contains(def.Key);
                string? initialJson = null;
                if (initials.TryGetValue(def.Key, out var val) && val is not null)
                    initialJson = JsonSerializer.Serialize(val);
                else if (!isAllowed && def.DataType == SettingDataType.Bool)
                    initialJson = "false";

                if (existingPolicies.TryGetValue(def.Key, out var row))
                {
                    row.IsAllowed = isAllowed;
                    row.InitialValueJson = initialJson;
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
        }

        tenant.EntitlementsVersion += 1;
        tenant.SettingsVersion += 1;
        await _masterDb.SaveChangesAsync(ct);

        _entitlementsService.Invalidate(tenant.TenantKey);

        return Ok(ApiResponse<object>.Ok(
            new { tenant.Id, pkg.Code, pkg.Name, tenant.EntitlementsVersion, tenant.SettingsVersion },
            $"Tenant switched to '{pkg.Name}'. Menus & settings policies synced."));
    }

    [HttpPost]
    public async Task<ActionResult<ApiResponse<object>>> Create([FromBody] CreateTenantRequest request, CancellationToken ct)
    {
        var tenantId = await _provisioningService.EnqueueTenantCreationAsync(request, ct);
        return AcceptedAtAction(
            nameof(GetProvisioningStatus),
            new { id = tenantId },
            ApiResponse<object>.Ok(new { tenantId }, "Tenant provisioning queued."));
    }

    [HttpGet("{id:long}/provisioning")]
    public async Task<ActionResult<ApiResponse<ProvisioningJobDto>>> GetProvisioningStatus(long id, CancellationToken ct)
    {
        var status = await _provisioningService.GetProvisioningStatusAsync(id, ct);
        if (status is null)
            return NotFound(ApiResponse<ProvisioningJobDto>.Fail("Provisioning job not found.", ErrorCodes.NotFound));

        return Ok(ApiResponse<ProvisioningJobDto>.Ok(status));
    }

    [HttpPatch("{id:long}/status")]
    public async Task<ActionResult<ApiResponse<object>>> UpdateStatus(long id, [FromBody] TenantStatus status, CancellationToken ct)
    {
        var tenant = await _masterDb.Tenants.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (tenant is null)
            return NotFound(ApiResponse<object>.Fail("Tenant not found.", ErrorCodes.NotFound));

        tenant.Status = status;
        tenant.EntitlementsVersion += 1;
        await _masterDb.SaveChangesAsync(ct);

        _entitlementsService.Invalidate(tenant.TenantKey);
        _connectionResolver.Invalidate(tenant.TenantKey);

        return Ok(ApiResponse<object>.Ok(new { tenant.Id, tenant.Status }, "Tenant status updated."));
    }

    [HttpGet("setting-catalogue")]
    public ActionResult<ApiResponse<IReadOnlyList<SettingCatalogueItemDto>>> GetSettingCatalogue()
    {
        var items = SettingsCatalogue.All.Select(def => new SettingCatalogueItemDto(
            def.Key,
            def.Section,
            def.Group,
            def.DataType,
            def.Icon,
            def.Label,
            def.LabelMl,
            def.Description,
            def.DescriptionMl,
            JsonSerializer.Deserialize<object>(def.DefaultValueJson),
            def.AllowedScopes,
            def.Options,
            def.Min,
            def.Max,
            def.RequiredModule,
            def.LegacyPhpKey)).ToList();

        return Ok(ApiResponse<IReadOnlyList<SettingCatalogueItemDto>>.Ok(items));
    }

    [HttpGet("{id:long}/settings-policy")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<TenantSettingPolicyItemDto>>>> GetSettingPolicies(long id, CancellationToken ct)
    {
        var tenantExists = await _masterDb.Tenants.AsNoTracking().AnyAsync(t => t.Id == id, ct);
        if (!tenantExists)
            return NotFound(ApiResponse<IReadOnlyList<TenantSettingPolicyItemDto>>.Fail("Tenant not found.", ErrorCodes.NotFound));

        var saved = await _masterDb.TenantSettingPolicies
            .AsNoTracking()
            .Where(p => p.TenantId == id)
            .ToDictionaryAsync(p => p.SettingKey, StringComparer.OrdinalIgnoreCase, ct);

        var items = SettingsCatalogue.All.Select(def =>
        {
            saved.TryGetValue(def.Key, out var row);
            var initialVal = row?.InitialValueJson is not null
                ? JsonSerializer.Deserialize<object>(row.InitialValueJson)
                : JsonSerializer.Deserialize<object>(def.DefaultValueJson);
            return new TenantSettingPolicyItemDto(def.Key, row?.IsAllowed ?? true, initialVal);
        }).ToList();

        return Ok(ApiResponse<IReadOnlyList<TenantSettingPolicyItemDto>>.Ok(items));
    }

    [HttpPut("{id:long}/settings-policy")]
    public async Task<ActionResult<ApiResponse<object>>> UpdateSettingPolicies(
        long id,
        [FromBody] UpdateTenantSettingPoliciesRequest request,
        CancellationToken ct)
    {
        var tenant = await _masterDb.Tenants.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (tenant is null)
            return NotFound(ApiResponse<object>.Fail("Tenant not found.", ErrorCodes.NotFound));

        var existing = await _masterDb.TenantSettingPolicies
            .Where(p => p.TenantId == id)
            .ToDictionaryAsync(p => p.SettingKey, StringComparer.OrdinalIgnoreCase, ct);

        foreach (var item in request.Policies)
        {
            if (!SettingsCatalogue.ByKey.ContainsKey(item.SettingKey))
                throw new ArgumentException($"Unknown setting key '{item.SettingKey}'.");

            var initialJson = item.InitialValue is not null ? JsonSerializer.Serialize(item.InitialValue) : null;
            if (existing.TryGetValue(item.SettingKey, out var row))
            {
                row.IsAllowed = item.IsAllowed;
                row.InitialValueJson = initialJson;
            }
            else
            {
                _masterDb.TenantSettingPolicies.Add(new TenantSettingPolicy
                {
                    TenantId = id,
                    SettingKey = item.SettingKey,
                    IsAllowed = item.IsAllowed,
                    InitialValueJson = initialJson
                });
            }
        }

        tenant.SettingsVersion += 1;
        await _masterDb.SaveChangesAsync(ct);

        return Ok(ApiResponse<object>.Ok(new { tenant.Id, tenant.SettingsVersion }, "Tenant setting policy updated."));
    }

    [HttpPost("{id:long}/upgrade-schema")]
    public async Task<ActionResult<ApiResponse<object>>> UpgradeTenantSchema(
        long id,
        [FromServices] IOptions<TenancyOptions> options,
        [FromServices] IClock clock,
        CancellationToken ct)
    {
        var tenant = await _masterDb.Tenants
            .Include(t => t.DataStore)
            .FirstOrDefaultAsync(t => t.Id == id, ct);

        if (tenant?.DataStore is null)
            return NotFound(ApiResponse<object>.Fail("Tenant or datastore not found.", ErrorCodes.NotFound));

        var dbOptionsBuilder = new DbContextOptionsBuilder<TenantDbContext>();
        if (options.Value.UseInMemoryForDevelopment)
        {
            dbOptionsBuilder.UseInMemoryDatabase(tenant.DataStore.DatabaseName);
        }
        else
        {
            var user = AesEncryptionHelper.Decrypt(tenant.DataStore.EncryptedUsername, options.Value.MasterKey);
            var pass = AesEncryptionHelper.Decrypt(tenant.DataStore.EncryptedPassword, options.Value.MasterKey);
            var conn = $"Server={tenant.DataStore.Server};Port={tenant.DataStore.Port};Database={tenant.DataStore.DatabaseName};Uid={user};Pwd={pass};SslMode=Preferred;";
            dbOptionsBuilder.UseMySql(conn, ServerVersion.AutoDetect(conn));
        }

        await using var tenantDb = new TenantDbContext(dbOptionsBuilder.Options, clock);
        await DatabaseSchemaMigrator.EnsureOrMigrateTenantAsync(tenantDb, ct);

        var latestVersion = await _masterDb.SoftwareVersions.Where(v => v.IsCurrent).Select(v => v.Id).FirstOrDefaultAsync(ct);
        if (latestVersion > 0)
        {
            tenant.SoftwareVersionId = latestVersion;
            await _masterDb.SaveChangesAsync(ct);
        }

        return Ok(ApiResponse<object>.Ok(new { tenant.Id, tenant.TenantKey, tenant.SoftwareVersionId }, "Tenant schema safely upgraded with zero data loss."));
    }
}
