using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Domain.Entities.Tenant;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Services;

/// <summary>
/// Manages per-entity master version counters and intelligent client caching manifests.
/// Prevents re-downloading masters on every screen and protects browsers when a master grows too large.
/// </summary>
public sealed class MasterSyncService : IMasterSyncService
{
    public const int DefaultCacheThreshold = 5000;

    private readonly TenantDbContext _tenantDb;
    private readonly MasterDbContext _masterDb;
    private readonly ITenantContext _tenantContext;

    public MasterSyncService(TenantDbContext tenantDb, MasterDbContext masterDb, ITenantContext tenantContext)
    {
        _tenantDb = tenantDb;
        _masterDb = masterDb;
        _tenantContext = tenantContext;
    }

    public async Task<MasterManifestResponse> GetManifestAsync(CancellationToken ct = default)
    {
        var versions = await _tenantDb.MasterSyncVersions.AsNoTracking()
            .ToDictionaryAsync(v => v.EntityName, v => v.CurrentVersion, StringComparer.OrdinalIgnoreCase, ct);

        long Ver(string name) => versions.TryGetValue(name, out var v) ? v : 1;

        var itemCount = await _tenantDb.Items.AsNoTracking().CountAsync(x => x.IsActive, ct);
        var customerCount = await _tenantDb.Customers.AsNoTracking().CountAsync(x => x.IsActive, ct);
        var supplierCount = await _tenantDb.Suppliers.AsNoTracking().CountAsync(x => x.IsActive, ct);
        var ledgerCount = await _tenantDb.Ledgers.AsNoTracking().CountAsync(x => x.IsActive, ct);
        var unitCount = await _tenantDb.UnitsOfMeasure.AsNoTracking().CountAsync(x => x.IsActive, ct);
        var categoryCount = await _tenantDb.ItemCategories.AsNoTracking().CountAsync(x => x.IsActive, ct);
        var taxCount = await _tenantDb.TaxMasters.AsNoTracking().CountAsync(x => x.IsActive, ct);
        var colourCount = await _tenantDb.ItemColours.AsNoTracking().CountAsync(x => x.IsActive, ct);
        var sizeCount = await _tenantDb.ItemSizes.AsNoTracking().CountAsync(x => x.IsActive, ct);
        var designCount = await _tenantDb.ItemDesigns.AsNoTracking().CountAsync(x => x.IsActive, ct);
        var brandCount = await _tenantDb.Brands.AsNoTracking().CountAsync(x => x.IsActive, ct);
        var hsnCount = await _tenantDb.HsnCodes.AsNoTracking().CountAsync(x => x.IsActive, ct);

        var items = new List<MasterEntityManifestItem>
        {
            BuildItem("items", Ver("items"), itemCount),
            BuildItem("customers", Ver("customers"), customerCount),
            BuildItem("suppliers", Ver("suppliers"), supplierCount),
            BuildItem("ledgers", Ver("ledgers"), ledgerCount),
            BuildItem("units", Ver("units"), unitCount),
            BuildItem("categories", Ver("categories"), categoryCount),
            BuildItem("taxes", Ver("taxes"), taxCount),
            BuildItem("colours", Ver("colours"), colourCount),
            BuildItem("sizes", Ver("sizes"), sizeCount),
            BuildItem("designs", Ver("designs"), designCount),
            BuildItem("brands", Ver("brands"), brandCount),
            BuildItem("hsnCodes", Ver("hsncodes"), hsnCount)
        };

        var globalVer = await GetGlobalMastersVersionAsync(ct);
        return new MasterManifestResponse(globalVer, items);
    }

    public async Task<MasterDeltaResponse> GetDeltaAsync(string entityName, long sinceVersion, CancellationToken ct = default)
    {
        var key = entityName.Trim().ToLowerInvariant();
        var currentVer = await _tenantDb.MasterSyncVersions.AsNoTracking()
            .Where(v => v.EntityName == key)
            .Select(v => v.CurrentVersion)
            .FirstOrDefaultAsync(ct);
        if (currentVer == 0) currentVer = 1;

        var requiresFull = sinceVersion <= 0;

        switch (key)
        {
            case "items":
            {
                var taxes = await _tenantDb.TaxMasters.AsNoTracking().ToDictionaryAsync(t => t.Id, ct);
                var cesses = await _tenantDb.CessMasters.AsNoTracking().ToDictionaryAsync(c => c.Id, ct);

                var q = _tenantDb.Items.AsNoTracking().Where(i => i.IsActive);
                if (!requiresFull) q = q.Where(i => i.SyncVersion > sinceVersion);

                var raw = await q.OrderBy(i => i.Name).Take(DefaultCacheThreshold).ToListAsync(ct);
                var deleted = requiresFull
                    ? []
                    : await _tenantDb.Items.IgnoreQueryFilters().AsNoTracking()
                        .Where(i => (i.IsDeleted || !i.IsActive) && i.SyncVersion > sinceVersion)
                        .Select(i => i.Id).ToListAsync(ct);

                var list = raw.Select(i =>
                {
                    var gst = i.TaxMasterId.HasValue && taxes.TryGetValue(i.TaxMasterId.Value, out var t) ? t.TotalRatePercent : 0m;
                    var cess = i.CessMasterId.HasValue && cesses.TryGetValue(i.CessMasterId.Value, out var c) ? c.RatePercent : 0m;
                    return (object)new CachedItemLookupDto(
                        i.Id, i.Code, i.Name, i.Barcode, i.CategoryId, i.BaseUnitId, i.HsnCode,
                        i.TaxMasterId, i.CessMasterId, gst, cess, i.CigaretteCessPerUnit, i.CigaretteCessPercent,
                        i.PurchaseRate, i.SalesRate, i.WholesaleRate, i.SpecialRate, i.MinimumRate, i.Mrp, i.PartNumber1,
                        i.TaxIncludedInSalesRate, i.TaxOnMrp,
                        i.TrackBatch, i.IsBranchSyncEligible, i.SyncVersion);
                }).ToList();

                return new MasterDeltaResponse(key, sinceVersion, currentVer, requiresFull, list, deleted);
            }
            case "customers":
            {
                var list = await _tenantDb.Customers.AsNoTracking()
                    .Where(c => c.IsActive)
                    .OrderBy(c => c.Name)
                    .Take(DefaultCacheThreshold)
                    .Select(c => (object)new CachedPartyLookupDto(c.Id, c.LedgerId, c.Code, c.Name, c.Phone, c.Gstin, c.StateCode, c.CreditDays))
                    .ToListAsync(ct);
                return new MasterDeltaResponse(key, sinceVersion, currentVer, true, list, []);
            }
            case "suppliers":
            {
                var list = await _tenantDb.Suppliers.AsNoTracking()
                    .Where(s => s.IsActive)
                    .OrderBy(s => s.Name)
                    .Take(DefaultCacheThreshold)
                    .Select(s => (object)new CachedPartyLookupDto(s.Id, s.LedgerId, s.Code, s.Name, s.Phone, s.Gstin, s.StateCode, s.CreditDays))
                    .ToListAsync(ct);
                return new MasterDeltaResponse(key, sinceVersion, currentVer, true, list, []);
            }
            case "ledgers":
            {
                var groups = await _tenantDb.LedgerGroups.AsNoTracking().ToDictionaryAsync(g => g.Id, g => g.Nature.ToString(), ct);
                var raw = await _tenantDb.Ledgers.AsNoTracking().Where(l => l.IsActive).OrderBy(l => l.Name).Take(DefaultCacheThreshold).ToListAsync(ct);
                var list = raw.Select(l => (object)new CachedLedgerLookupDto(
                    l.Id, l.LedgerGroupId, l.Code, l.Name,
                    groups.TryGetValue(l.LedgerGroupId, out var nat) ? nat : "Assets",
                    l.EnableBillByBillAgeing, l.StateCode)).ToList();
                return new MasterDeltaResponse(key, sinceVersion, currentVer, true, list, []);
            }
            case "units":
            {
                var list = await _tenantDb.UnitsOfMeasure.AsNoTracking().Where(u => u.IsActive).OrderBy(u => u.Name).Cast<object>().ToListAsync(ct);
                return new MasterDeltaResponse(key, sinceVersion, currentVer, true, list, []);
            }
            case "categories":
            {
                var list = await _tenantDb.ItemCategories.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Name).Cast<object>().ToListAsync(ct);
                return new MasterDeltaResponse(key, sinceVersion, currentVer, true, list, []);
            }
            case "taxes":
            {
                var list = await _tenantDb.TaxMasters.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.TotalRatePercent).Cast<object>().ToListAsync(ct);
                return new MasterDeltaResponse(key, sinceVersion, currentVer, true, list, []);
            }
            case "colours":
            {
                var list = await _tenantDb.ItemColours.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Name).Cast<object>().ToListAsync(ct);
                return new MasterDeltaResponse(key, sinceVersion, currentVer, true, list, []);
            }
            case "sizes":
            {
                var list = await _tenantDb.ItemSizes.AsNoTracking().Where(s => s.IsActive).OrderBy(s => s.SortOrder).ThenBy(s => s.Name).Cast<object>().ToListAsync(ct);
                return new MasterDeltaResponse(key, sinceVersion, currentVer, true, list, []);
            }
            case "designs":
            {
                var list = await _tenantDb.ItemDesigns.AsNoTracking().Where(d => d.IsActive).OrderBy(d => d.Name).Cast<object>().ToListAsync(ct);
                return new MasterDeltaResponse(key, sinceVersion, currentVer, true, list, []);
            }
            case "brands":
            {
                var list = await _tenantDb.Brands.AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Name).Cast<object>().ToListAsync(ct);
                return new MasterDeltaResponse(key, sinceVersion, currentVer, true, list, []);
            }
            case "hsncodes":
            {
                var list = await _tenantDb.HsnCodes.AsNoTracking().Where(h => h.IsActive).OrderBy(h => h.Code).Cast<object>().ToListAsync(ct);
                return new MasterDeltaResponse(key, sinceVersion, currentVer, true, list, []);
            }
            default:
                throw new ArgumentException($"Unsupported master entity '{entityName}'.");
        }
    }

    public async Task<long> BumpEntityVersionAsync(string entityName, CancellationToken ct = default)
    {
        var key = entityName.Trim().ToLowerInvariant();
        var row = await _tenantDb.MasterSyncVersions.FirstOrDefaultAsync(v => v.EntityName == key, ct);
        if (row is null)
        {
            row = new MasterSyncVersion { EntityName = key, CurrentVersion = 2 };
            _tenantDb.MasterSyncVersions.Add(row);
        }
        else
        {
            row.CurrentVersion += 1;
        }
        await _tenantDb.SaveChangesAsync(ct);

        if (!string.IsNullOrWhiteSpace(_tenantContext.TenantKey))
        {
            var tenant = await _masterDb.Tenants.FirstOrDefaultAsync(t => t.TenantKey == _tenantContext.TenantKey, ct);
            if (tenant is not null)
            {
                tenant.MastersVersion += 1;
                await _masterDb.SaveChangesAsync(ct);
            }
        }

        return row.CurrentVersion;
    }

    private static MasterEntityManifestItem BuildItem(string name, long version, int count) =>
        new(name, version, count, count <= DefaultCacheThreshold, DefaultCacheThreshold);

    private async Task<long> GetGlobalMastersVersionAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_tenantContext.TenantKey)) return 1;
        return await _masterDb.Tenants.AsNoTracking()
            .Where(t => t.TenantKey == _tenantContext.TenantKey)
            .Select(t => t.MastersVersion)
            .FirstOrDefaultAsync(ct);
    }
}
