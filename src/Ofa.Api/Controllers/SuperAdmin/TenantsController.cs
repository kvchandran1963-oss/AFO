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
using Ofa.Domain.Entities.Tenant;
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
        tenantDb.Database.SetCommandTimeout(180);
        await DatabaseSchemaMigrator.EnsureOrMigrateTenantAsync(tenantDb, ct);
        tenantDb.ChangeTracker.AutoDetectChangesEnabled = false;

        var latestVersion = await _masterDb.SoftwareVersions.Where(v => v.IsCurrent).Select(v => v.Id).FirstOrDefaultAsync(ct);
        if (latestVersion > 0)
        {
            tenant.SoftwareVersionId = latestVersion;
            await _masterDb.SaveChangesAsync(ct);
        }

        return Ok(ApiResponse<object>.Ok(new { tenant.Id, tenant.TenantKey, tenant.SoftwareVersionId }, "Tenant schema safely upgraded with zero data loss."));
    }

    [HttpPost("{id:long}/seed-full-demo")]
    public async Task<ActionResult<ApiResponse<object>>> SeedFullDemoTenant(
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
        tenantDb.Database.SetCommandTimeout(180);
        await DatabaseSchemaMigrator.EnsureOrMigrateTenantAsync(tenantDb, ct);
        tenantDb.ChangeTracker.AutoDetectChangesEnabled = false;

        var branchId = await tenantDb.Branches.Select(b => b.Id).FirstOrDefaultAsync(ct);
        if (branchId == 0) branchId = 1;

        // 1. Units, Taxes, Categories, Brands, Godowns, ItemTypes
        if (!await tenantDb.UnitsOfMeasure.AnyAsync(ct))
        {
            tenantDb.UnitsOfMeasure.AddRange(
                new UnitOfMeasure { Code = "PCS", Name = "Pieces", DecimalPlaces = 0, IsActive = true },
                new UnitOfMeasure { Code = "BOX", Name = "Box", DecimalPlaces = 0, IsActive = true },
                new UnitOfMeasure { Code = "STRIP", Name = "Strip", DecimalPlaces = 0, IsActive = true },
                new UnitOfMeasure { Code = "KG", Name = "Kilogram", DecimalPlaces = 3, IsActive = true },
                new UnitOfMeasure { Code = "UNIT", Name = "Vehicle Unit", DecimalPlaces = 0, IsActive = true },
                new UnitOfMeasure { Code = "SVC", Name = "Service", DecimalPlaces = 0, IsActive = true });
        }
        if (!await tenantDb.TaxMasters.AnyAsync(ct))
        {
            tenantDb.TaxMasters.AddRange(
                new TaxMaster { Code = "GST0", Name = "GST 0%", TotalRatePercent = 0, CgstPercent = 0, SgstPercent = 0, IgstPercent = 0, IsActive = true },
                new TaxMaster { Code = "GST5", Name = "GST 5%", TotalRatePercent = 5, CgstPercent = 2.5m, SgstPercent = 2.5m, IgstPercent = 5, IsActive = true },
                new TaxMaster { Code = "GST12", Name = "GST 12%", TotalRatePercent = 12, CgstPercent = 6, SgstPercent = 6, IgstPercent = 12, IsActive = true },
                new TaxMaster { Code = "GST18", Name = "GST 18%", TotalRatePercent = 18, CgstPercent = 9, SgstPercent = 9, IgstPercent = 18, IsActive = true },
                new TaxMaster { Code = "GST28", Name = "GST 28%", TotalRatePercent = 28, CgstPercent = 14, SgstPercent = 14, IgstPercent = 28, IsActive = true });
        }
        if (!await tenantDb.Godowns.AnyAsync(ct))
        {
            tenantDb.Godowns.AddRange(
                new Godown { BranchId = branchId, Code = "MAIN", Name = "Main Store", IsActive = true },
                new Godown { BranchId = branchId, Code = "PHARMA", Name = "Pharma Cold Room", IsActive = true },
                new Godown { BranchId = branchId, Code = "YARD", Name = "Vehicle Yard", IsActive = true });
        }

        var profileList = new[] { "Standard", "Medicine", "Vehicle", "Electronics", "Grocery", "Service" };
        var existingTypes = await tenantDb.ItemTypes.ToListAsync(ct);
        foreach (var pk in profileList)
        {
            if (!existingTypes.Any(t => t.ProfileKind == pk))
            {
                tenantDb.ItemTypes.Add(new ItemType
                {
                    Code = pk.ToUpperInvariant(),
                    Name = pk == "Medicine" ? "Medicine / Pharmacy" : pk == "Vehicle" ? "Vehicle Buy & Sell" : pk,
                    ProfileKind = pk,
                    TrackInventory = pk != "Service",
                    IsActive = true
                });
            }
        }
        var existingCats = await tenantDb.ItemCategories.ToListAsync(ct);
        foreach (var pk in profileList)
        {
            if (!existingCats.Any(c => c.Name == pk))
                tenantDb.ItemCategories.Add(new ItemCategory { Code = $"CAT-{pk[..3].ToUpper()}", Name = pk, IsActive = true });
        }
        await tenantDb.SaveChangesAsync(ct);

        var types = await tenantDb.ItemTypes.AsNoTracking().ToListAsync(ct);
        var cats = await tenantDb.ItemCategories.AsNoTracking().ToListAsync(ct);
        var units = await tenantDb.UnitsOfMeasure.AsNoTracking().ToListAsync(ct);
        var taxes = await tenantDb.TaxMasters.AsNoTracking().ToListAsync(ct);
        var defUnitId = units.First().Id;
        var defTaxId = taxes.FirstOrDefault(t => t.TotalRatePercent == 12)?.Id ?? taxes.First().Id;

        // 2. Seed 30 Suppliers per Item Type (180 total)
        int supAdded = 0;
        if (await tenantDb.Suppliers.CountAsync(ct) < 180)
        {
            var supBatch = new List<Supplier>(180);
            foreach (var pk in profileList)
            {
                for (int s = 1; s <= 30; s++)
                {
                    supBatch.Add(new Supplier
                    {
                        BranchId = branchId,
                        Code = $"SUP-{pk[..3].ToUpper()}-{s:D3}",
                        Name = $"{pk} Supplier {s:D2} Pvt Ltd",
                        Phone = $"98470{supAdded:D5}",
                        StateCode = "32",
                        City = "Kochi",
                        CreditDays = 30,
                        CreditLimit = 500000m,
                        IsActive = true
                    });
                    supAdded++;
                }
            }
            tenantDb.Suppliers.AddRange(supBatch);
            await tenantDb.SaveChangesAsync(ct);
        }

        // 3. Seed 1,000 Customers
        int custAdded = 0;
        if (await tenantDb.Customers.CountAsync(ct) < 1000)
        {
            var custBatch = new List<Customer>(1000);
            for (int c = 1; c <= 1000; c++)
            {
                custBatch.Add(new Customer
                {
                    BranchId = branchId,
                    Code = $"CUST-{c:D4}",
                    Name = $"Demo Customer {c:D4}",
                    Phone = $"94471{c:D5}",
                    StateCode = "32",
                    City = c % 2 == 0 ? "Kochi" : "Kozhikode",
                    CreditDays = 30,
                    CreditLimit = 100000m,
                    PriceTier = "SalesRate",
                    IsActive = true
                });
                custAdded++;
            }
            tenantDb.Customers.AddRange(custBatch);
            await tenantDb.SaveChangesAsync(ct);
        }

        // 4. Seed 1,000 Items per Item Type (6,000 total)
        int itemsAdded = 0;
        if (await tenantDb.Items.CountAsync(ct) < 6000)
        {
            var itemBatch = new List<Item>(1000);
            foreach (var pk in profileList)
            {
                var tId = types.First(t => t.ProfileKind == pk).Id;
                var cId = cats.FirstOrDefault(c => c.Name == pk)?.Id ?? cats.First().Id;
                for (int idx = 1; idx <= 1000; idx++)
                {
                    var attrs = pk switch
                    {
                        "Medicine" => $"{{\"storageTemp\":\"{(idx % 4 == 0 ? "Cold Chain (2°C-8°C)" : "Room Temp (<25°C)")}\",\"scheduleType\":\"{(idx % 3 == 0 ? "Schedule H" : "OTC")}\",\"composition\":\"Compound Formula {idx}\",\"packingSize\":\"10 Tabs\"}}",
                        "Vehicle" => $"{{\"modelYear\":\"{2018 + (idx % 9)}\",\"registrationNo\":\"KL-07-{(char)('A' + (idx % 26))}{(char)('A' + ((idx / 26) % 26))}-{1000 + idx}\",\"chassisNo\":\"MA3EUA61S00{idx:D6}\",\"engineNo\":\"K12MN{idx:D6}\",\"fuelType\":\"{(idx % 3 == 0 ? "Diesel" : "Petrol")}\"}}",
                        "Electronics" => $"{{\"modelNo\":\"MOD-{idx:D4}\",\"serviceType\":\"1 Year Brand Warranty\"}}",
                        "Grocery" => $"{{\"pluCode\":\"PLU{idx:D4}\",\"shelfLifeDays\":\"180\",\"fssaiMark\":\"Veg\"}}",
                        _ => null
                    };
                    var pRate = pk == "Vehicle" ? 250000m + (idx * 500m) : 50m + (idx % 400);
                    var sRate = Math.Round(pRate * 1.25m, 2);
                    itemBatch.Add(new Item
                    {
                        BranchId = branchId,
                        Code = $"{pk[..3].ToUpper()}-{idx:D4}",
                        Name = $"{pk} Demo Item {idx:D4}",
                        Barcode = $"890{(int)Array.IndexOf(profileList, pk) + 1}{idx:D8}",
                        IsAutoBarcode = true,
                        HsnCode = pk == "Medicine" ? "3004" : pk == "Vehicle" ? "8703" : "9999",
                        CategoryId = cId,
                        ItemTypeId = tId,
                        BaseUnitId = defUnitId,
                        TaxMasterId = defTaxId,
                        TrackBatch = pk is "Medicine" or "Grocery",
                        TrackExpiry = pk is "Medicine" or "Grocery",
                        PurchaseRate = pRate,
                        LandingCost = pRate,
                        SalesRate = sRate,
                        Mrp = Math.Round(sRate * 1.1m, 2),
                        OpeningStockQty = pk == "Service" ? 0 : 25,
                        ProfileAttributesJson = attrs,
                        IsActive = true
                    });
                    itemsAdded++;
                    if (itemBatch.Count >= 1000)
                    {
                        tenantDb.Items.AddRange(itemBatch);
                        await tenantDb.SaveChangesAsync(ct);
                        itemBatch.Clear();
                    }
                }
            }
            if (itemBatch.Count > 0)
            {
                tenantDb.Items.AddRange(itemBatch);
                await tenantDb.SaveChangesAsync(ct);
            }
        }

        // 5. Seed Clinic Doctors & Lab Tests
        if (!await tenantDb.ClinicDoctors.AnyAsync(ct))
        {
            tenantDb.ClinicDoctors.AddRange(
                new ClinicDoctor { Code = "DR-001", Name = "Arjun Nair", Specialization = "General Physician", ConsultationFee = 300m },
                new ClinicDoctor { Code = "DR-002", Name = "Meera Menon", Specialization = "Pediatrics", ConsultationFee = 400m },
                new ClinicDoctor { Code = "DR-003", Name = "Suresh Kumar", Specialization = "Cardiology", ConsultationFee = 600m });
        }
        if (!await tenantDb.ClinicTestsCatalog.AnyAsync(ct))
        {
            tenantDb.ClinicTestsCatalog.AddRange(
                new ClinicTestCatalog { Code = "TST-CBC", Name = "Complete Blood Count (CBC)", Category = "Blood Check", SampleType = "Blood", NormalRange = "4.5 - 11.0", Unit = "10^3/uL", Price = 350m },
                new ClinicTestCatalog { Code = "TST-FBS", Name = "Fasting Blood Sugar (FBS)", Category = "Blood Check", SampleType = "Blood", NormalRange = "70 - 100", Unit = "mg/dL", Price = 150m },
                new ClinicTestCatalog { Code = "TST-LIP", Name = "Lipid Profile", Category = "Blood Check", SampleType = "Blood", NormalRange = "< 200", Unit = "mg/dL", Price = 650m },
                new ClinicTestCatalog { Code = "TST-ECG", Name = "12-Lead ECG", Category = "Cardiac", SampleType = "Non-Invasive", NormalRange = "Normal Sinus Rhythm", Unit = "-", Price = 400m },
                new ClinicTestCatalog { Code = "TST-MRI", Name = "MRI Brain / Spine Scan", Category = "Imaging / Scan", SampleType = "Imaging", NormalRange = "Normal Study", Unit = "-", Price = 4500m });
        }
        await tenantDb.SaveChangesAsync(ct);

        return Ok(ApiResponse<object>.Ok(
            new { tenant.TenantKey, itemsAdded, custAdded, supAdded },
            $"Seeded demo data for '{tenant.TenantKey}': {itemsAdded} items, {custAdded} customers, {supAdded} suppliers, plus Clinic Doctors & Lab Tests."));
    }

    public sealed record ApplyRegionPresetRequest(string RegionProfile);

    [HttpPut("{id:long}/region-preset")]
    public async Task<ActionResult<ApiResponse<object>>> ApplyRegionPreset(
        long id,
        [FromBody] ApplyRegionPresetRequest req,
        [FromServices] IOptions<TenancyOptions> options,
        [FromServices] IClock clock,
        CancellationToken ct)
    {
        var tenant = await _masterDb.Tenants
            .Include(t => t.DataStore)
            .FirstOrDefaultAsync(t => t.Id == id, ct);

        if (tenant?.DataStore is null)
            return NotFound(ApiResponse<object>.Fail("Tenant or datastore not found.", ErrorCodes.NotFound));

        var profile = string.IsNullOrWhiteSpace(req.RegionProfile) ? "India_GST" : req.RegionProfile.Trim();
        var (country, currCode, currSym, precision, isGst, taxSys, secLang, zatca) = profile switch
        {
            "Gulf_VAT_KSA" => ("SA", "SAR", "SAR", "2", "false", "VAT", "Arabic", "true"),
            "Gulf_VAT_UAE" => ("AE", "AED", "AED", "2", "false", "VAT", "Arabic", "true"),
            "Gulf_VAT_OMN" => ("OM", "OMR", "OMR", "3", "false", "VAT", "Arabic", "true"),
            "Gulf_VAT_BHR" => ("BH", "BHD", "BHD", "3", "false", "VAT", "Arabic", "true"),
            _ => ("IN", "INR", "₹", "2", "true", "GST", "Malayalam", "false")
        };

        tenant.CountryCode = country;
        tenant.CurrencyCode = currCode;
        tenant.SettingsVersion++;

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
        var updates = new Dictionary<string, string>
        {
            ["company.regionProfile"] = profile,
            ["company.taxSystem"] = taxSys,
            ["company.taxSystem.isGst"] = isGst,
            ["company.language.secondary"] = secLang,
            ["company.currencyCode"] = currCode,
            ["company.currencySymbol"] = currSym,
            ["company.roundOffPrecision"] = precision,
            ["tax.zatcaQrEnabled"] = zatca
        };

        var existing = await tenantDb.SettingEntries.Where(s => s.BranchId == null && updates.Keys.Contains(s.Key)).ToListAsync(ct);
        foreach (var kv in updates)
        {
            var row = existing.FirstOrDefault(x => x.Key == kv.Key);
            if (row is null)
            {
                tenantDb.SettingEntries.Add(new SettingEntry { Key = kv.Key, ValueJson = kv.Value });
            }
            else
            {
                row.ValueJson = kv.Value;
            }
        }

        await tenantDb.SaveChangesAsync(ct);
        await _masterDb.SaveChangesAsync(ct);

        return Ok(ApiResponse<object>.Ok(new { tenant.Id, tenant.TenantKey, profile, country, currCode, taxSys, secLang }, $"Applied '{profile}' preset to '{tenant.CompanyName}'."));
    }
}
