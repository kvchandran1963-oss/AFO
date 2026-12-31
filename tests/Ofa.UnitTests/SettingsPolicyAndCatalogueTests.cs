using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Application.Settings;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Master;
using Ofa.Domain.Enums;
using Ofa.Infrastructure;
using Ofa.Infrastructure.Persistence;
using Ofa.Infrastructure.Services;
using Ofa.Infrastructure.Tenancy;
using Xunit;

namespace Ofa.UnitTests;

public sealed class SettingsPolicyAndCatalogueTests
{
    private static (MasterDbContext Master, TenantDbContext Tenant, TenantResolutionState Ctx) CreateContexts()
    {
        var clock = new SystemUtcClock();
        var mOpt = new DbContextOptionsBuilder<MasterDbContext>()
            .UseInMemoryDatabase($"m_pol_{Guid.NewGuid()}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var tOpt = new DbContextOptionsBuilder<TenantDbContext>()
            .UseInMemoryDatabase($"t_pol_{Guid.NewGuid()}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        return (new MasterDbContext(mOpt, clock), new TenantDbContext(tOpt, clock),
            new TenantResolutionState { TenantKey = "kerala-shop", UserId = 10, BranchId = 1 });
    }

    [Fact]
    public void Catalogue_AllSettings_HaveIcons_UniqueKeys_AndBilingualExplanations()
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Assert.NotEmpty(SettingsCatalogue.All);

        foreach (var def in SettingsCatalogue.All)
        {
            Assert.True(keys.Add(def.Key), $"Duplicate setting key: {def.Key}");
            Assert.False(string.IsNullOrWhiteSpace(def.Icon), $"Missing FontAwesome icon on {def.Key}");
            Assert.StartsWith("fa-", def.Icon);
            Assert.False(string.IsNullOrWhiteSpace(def.Label), $"Missing English label on {def.Key}");
            Assert.False(string.IsNullOrWhiteSpace(def.LabelMl), $"Missing Malayalam label on {def.Key}");
            Assert.False(string.IsNullOrWhiteSpace(def.Description), $"Missing English description on {def.Key}");
            Assert.False(string.IsNullOrWhiteSpace(def.DescriptionMl), $"Missing Malayalam description on {def.Key}");
        }
    }

    [Fact]
    public async Task SuperAdminPolicy_GatesVisibleSettings_AndSeedsInitialDefaults()
    {
        var (master, tenant, ctx) = CreateContexts();
        await using var _ = master;
        await using var __ = tenant;

        // Seed minimal modules & starter package (only general + inventory + billing; NO production)
        var modGen = new AppModule { Key = "general", Name = "General" };
        var modInv = new AppModule { Key = "inventory", Name = "Inventory" };
        var modBill = new AppModule { Key = "billing", Name = "Billing" };
        master.AppModules.AddRange(modGen, modInv, modBill);
        await master.SaveChangesAsync();

        var pkg = new Package { Code = "BASIC", Name = "Basic Retail", Kind = PackageKind.BasePlan, IsActive = true };
        master.Packages.Add(pkg);
        await master.SaveChangesAsync();

        master.PackageModules.AddRange(
            new PackageModule { PackageId = pkg.Id, AppModuleId = modGen.Id },
            new PackageModule { PackageId = pkg.Id, AppModuleId = modInv.Id },
            new PackageModule { PackageId = pkg.Id, AppModuleId = modBill.Id });
        await master.SaveChangesAsync();

        var queue = new TenantProvisioningQueue();
        var options = Options.Create(new TenancyOptions
        {
            MasterKey = "12345678901234567890123456789012",
            UseInMemoryForDevelopment = true
        });
        var prov = new TenantProvisioningService(master, queue, options, new SystemUtcClock());

        var tenantId = await prov.EnqueueTenantCreationAsync(new CreateTenantRequest(
            TenantKey: "kerala-shop",
            CompanyName: "Malabar Retail",
            CountryCode: "IN",
            CurrencyCode: "INR",
            AdminUsername: "admin",
            AdminFullName: "Owner",
            AdminEmail: "owner@malabar.in",
            AdminPassword: "StrongPassword!1",
            PackageId: pkg.Id,
            AllowedSettingKeys: ["inventory.itemSizeEnabled", "inventory.itemColourEnabled", "sales.roundOffEnabled"],
            InitialSettingValues: new Dictionary<string, object?>
            {
                ["inventory.itemSizeEnabled"] = true,
                ["inventory.itemColourEnabled"] = false
            }));

        Assert.True(tenantId > 0);
        var savedPolicies = await master.TenantSettingPolicies.Where(p => p.TenantId == tenantId).ToListAsync();
        Assert.Equal(SettingsCatalogue.All.Count, savedPolicies.Count);

        var settingsService = new SettingsService(tenant, master, ctx);
        var resolved = await settingsService.GetResolvedSettingsAsync(new SettingScopeContext(BranchId: 1));

        // Only the 3 allowed settings are visible to this tenant, and initial value is honoured
        Assert.Equal(3, resolved.Settings.Count);
        var sizeSetting = resolved.Settings.Single(s => s.Key == "inventory.itemSizeEnabled");
        Assert.Equal(true, sizeSetting.Value);
        Assert.Equal("fa-solid fa-ruler-combined", sizeSetting.Icon);
        Assert.False(string.IsNullOrWhiteSpace(sizeSetting.LabelMl));

        // Tenant can toggle an allowed setting
        await settingsService.SaveSettingsAsync(new SaveSettingsRequest(
            SettingScope.Company, null, null, null, null,
            [new SaveSettingItem("inventory.itemColourEnabled", true)]), updatedByUserId: 10);

        var afterToggle = await settingsService.GetResolvedSettingsAsync(new SettingScopeContext(BranchId: 1));
        Assert.Equal(true, afterToggle.Settings.Single(s => s.Key == "inventory.itemColourEnabled").Value);

        // Tenant CANNOT modify a setting blocked by SuperAdmin policy (e.g. inventory.itemDesignEnabled)
        await Assert.ThrowsAsync<InvalidOperationException>(() => settingsService.SaveSettingsAsync(
            new SaveSettingsRequest(SettingScope.Company, null, null, null, null,
                [new SaveSettingItem("inventory.itemDesignEnabled", true)]),
            updatedByUserId: 10));
    }

    [Fact]
    public async Task EssentialPackage_ExcludesHighTierItemAndTransactionSettings_Automatically()
    {
        var (master, tenant, ctx) = CreateContexts();
        ctx.TenantKey = "essential-shop";
        await using var _ = master;
        await using var __ = tenant;

        await MasterCatalogSeeder.SeedAsync(master);
        var essentialPkg = await master.Packages.FirstAsync(p => p.Code == "ESSENTIAL");

        var queue = new TenantProvisioningQueue();
        var options = Options.Create(new TenancyOptions
        {
            MasterKey = "12345678901234567890123456789012",
            UseInMemoryForDevelopment = true
        });
        var prov = new TenantProvisioningService(master, queue, options, new SystemUtcClock());

        var tenantId = await prov.EnqueueTenantCreationAsync(new CreateTenantRequest(
            TenantKey: "essential-shop",
            CompanyName: "Essential Retail Suite",
            CountryCode: "IN",
            CurrencyCode: "INR",
            AdminUsername: "admin",
            AdminFullName: "Owner",
            AdminEmail: "owner@essential.in",
            AdminPassword: "StrongPassword!1",
            PackageId: essentialPkg.Id));

        Assert.True(tenantId > 0);

        var settingsService = new SettingsService(tenant, master, ctx);
        var resolved = await settingsService.GetResolvedSettingsAsync(new SettingScopeContext(BranchId: 1));
        var keys = resolved.Settings.Select(s => s.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Plain/Essential features allowed
        Assert.Contains("inventory.autoBarcodeEnabled", keys);
        Assert.Contains("sales.posEnabled", keys);
        Assert.Contains("sales.roundOffEnabled", keys);

        // High-paid features MUST NOT be present or editable on Essential
        Assert.DoesNotContain("inventory.qtyWisePricingEnabled", keys);
        Assert.DoesNotContain("inventory.itemSpecsEnabled", keys);
        Assert.DoesNotContain("inventory.multiPriceTiersEnabled", keys);
        Assert.DoesNotContain("inventory.godownEnabled", keys);
        Assert.DoesNotContain("sales.salesOrdersEnabled", keys);
        Assert.DoesNotContain("billing.transportAndShippingEnabled", keys);
        Assert.DoesNotContain("accounting.journalAndContraEnabled", keys);
        Assert.DoesNotContain("production.enabled", keys);
    }
}
