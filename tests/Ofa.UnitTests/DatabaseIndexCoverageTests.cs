using Microsoft.EntityFrameworkCore;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Master;
using Ofa.Domain.Entities.Tenant;
using Ofa.Infrastructure.Persistence;
using Xunit;

namespace Ofa.UnitTests;

public sealed class DatabaseIndexCoverageTests
{
    [Fact]
    public void MasterAndTenantDbContexts_HaveComprehensiveIndexes_AndBoundedIndexedStringLengths()
    {
        var clock = new SystemUtcClock();
        var mOpt = new DbContextOptionsBuilder<MasterDbContext>().UseInMemoryDatabase($"idx_m_{Guid.NewGuid()}").Options;
        var tOpt = new DbContextOptionsBuilder<TenantDbContext>().UseInMemoryDatabase($"idx_t_{Guid.NewGuid()}").Options;

        using var master = new MasterDbContext(mOpt, clock);
        using var tenant = new TenantDbContext(tOpt, clock);

        // 1. Verify high-traffic Master tables carry indexes
        Assert.True(master.Model.FindEntityType(typeof(Tenant))!.GetIndexes().Count() >= 2);
        Assert.True(master.Model.FindEntityType(typeof(TenantSubscription))!.GetIndexes().Any());
        Assert.True(master.Model.FindEntityType(typeof(TenantSettingPolicy))!.GetIndexes().Any());
        Assert.True(master.Model.FindEntityType(typeof(ProvisioningJob))!.GetIndexes().Any());

        // 2. Verify high-volume Tenant tables carry composite/lookup indexes
        Assert.True(tenant.Model.FindEntityType(typeof(Item))!.GetIndexes().Count() >= 6);
        Assert.True(tenant.Model.FindEntityType(typeof(SalesInvoice))!.GetIndexes().Count() >= 5);
        Assert.True(tenant.Model.FindEntityType(typeof(PurchaseInvoice))!.GetIndexes().Count() >= 4);
        Assert.True(tenant.Model.FindEntityType(typeof(LedgerEntry))!.GetIndexes().Count() >= 4);
        Assert.True(tenant.Model.FindEntityType(typeof(ItemLedgerEntry))!.GetIndexes().Count() >= 3);
        Assert.True(tenant.Model.FindEntityType(typeof(BillAgeing))!.GetIndexes().Count() >= 3);
        Assert.True(tenant.Model.FindEntityType(typeof(ChequeRegisterEntry))!.GetIndexes().Count() >= 3);
        Assert.True(tenant.Model.FindEntityType(typeof(StockAdjustment))!.GetIndexes().Count() >= 2);
        Assert.True(tenant.Model.FindEntityType(typeof(SalesQuotation))!.GetIndexes().Count() >= 3);
        Assert.True(tenant.Model.FindEntityType(typeof(DeliveryNote))!.GetIndexes().Count() >= 3);
        Assert.True(tenant.Model.FindEntityType(typeof(Loadsheet))!.GetIndexes().Count() >= 2);
        Assert.True(tenant.Model.FindEntityType(typeof(ProductionJobCard))!.GetIndexes().Count() >= 3);
        Assert.True(tenant.Model.FindEntityType(typeof(MaterialIssue))!.GetIndexes().Count() >= 3);
        Assert.True(tenant.Model.FindEntityType(typeof(PriceList))!.GetIndexes().Count() >= 2);
        Assert.True(tenant.Model.FindEntityType(typeof(ItemUnitConversion))!.GetIndexes().Count() >= 2);
        Assert.True(tenant.Model.FindEntityType(typeof(KitBundle))!.GetIndexes().Count() >= 2);

        // 3. Guarantee EVERY indexed string column across both databases has bounded MaxLength for MySQL CREATE INDEX
        foreach (var ctxName in new[] { ("Master", master.Model), ("Tenant", tenant.Model) })
        {
            foreach (var entity in ctxName.Item2.GetEntityTypes())
            {
                foreach (var index in entity.GetIndexes())
                {
                    foreach (var prop in index.Properties)
                    {
                        if (prop.ClrType == typeof(string))
                        {
                            var maxLen = prop.GetMaxLength();
                            Assert.True(maxLen is > 0 and <= 256,
                                $"{ctxName.Item1} {entity.ClrType.Name}.{prop.Name} is indexed without bounded MaxLength (<=256) for MySQL CREATE INDEX.");
                        }
                    }
                }
            }
        }

        // 4. Verify Parent Master SQL script covers every MasterDbContext table & primary seed sections
        var sqlPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", "database", "parent_master_db.sql"));
        Assert.True(File.Exists(sqlPath), $"Expected SQL script at {sqlPath}");
        var sql = File.ReadAllText(sqlPath);
        foreach (var table in new[]
        {
            "Tenants", "TenantDataStores", "AppModules", "AppMenus", "AppMenuActions",
            "Packages", "PackageModules", "PackageFeatures", "PackageLimits",
            "TenantSubscriptions", "TenantEntitlementOverrides", "TenantSettingPolicies",
            "ProvisioningJobs", "SoftwareVersions"
        })
        {
            Assert.Contains($"CREATE TABLE IF NOT EXISTS `{table}`", sql);
        }
        Assert.Contains("ENTERPRISE-ERP", sql);
        Assert.Contains("RETAIL-STARTER", sql);
        Assert.Contains("gst.einvoice", sql);
    }
}
