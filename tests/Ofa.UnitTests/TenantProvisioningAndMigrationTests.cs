using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Ofa.Api.HostedServices;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Master;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;
using Ofa.Infrastructure.Tenancy;
using Xunit;

namespace Ofa.UnitTests;

public sealed class TenantProvisioningAndMigrationTests
{
    [Fact]
    public async Task ProvisioningSeeder_CreatesAllPrimaryMasters_Roles_DocumentTypes_Parties_And_Taxes()
    {
        var clock = new SystemUtcClock();
        var mOpt = new DbContextOptionsBuilder<MasterDbContext>()
            .UseInMemoryDatabase($"m_prov_{Guid.NewGuid()}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var tOpt = new DbContextOptionsBuilder<TenantDbContext>()
            .UseInMemoryDatabase($"t_prov_{Guid.NewGuid()}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        await using var master = new MasterDbContext(mOpt, clock);
        await using var tenantDb = new TenantDbContext(tOpt, clock);

        var tenant = new Tenant
        {
            TenantKey = "freshco",
            CompanyName = "Fresh Co Retail",
            CountryCode = "IN",
            CurrencyCode = "INR",
            Status = TenantStatus.Provisioning
        };
        master.Tenants.Add(tenant);
        await master.SaveChangesAsync();

        master.TenantSettingPolicies.Add(new TenantSettingPolicy
        {
            TenantId = tenant.Id,
            SettingKey = "inventory.itemSizeEnabled",
            IsAllowed = true,
            InitialValueJson = "true"
        });
        await master.SaveChangesAsync();

        var workItem = new ProvisioningWorkItem(tenant.Id, "admin", "Owner", "owner@freshco.in", "Pass@1234");
        await TenantProvisioningWorker.SeedTenantDefaultsAsync(tenantDb, master, tenant, workItem, clock, CancellationToken.None);

        // 1. Organization & Financial Year
        Assert.Equal(1, await tenantDb.Companies.CountAsync());
        Assert.Equal(1, await tenantDb.Branches.CountAsync());
        Assert.Equal(1, await tenantDb.Godowns.CountAsync());
        Assert.Equal(1, await tenantDb.FinancialYears.CountAsync());

        // 2. Standard Roles & Admin User
        Assert.True(await tenantDb.Roles.CountAsync() >= 5);
        Assert.Equal(1, await tenantDb.Users.CountAsync());

        // 3. Complete DocumentTypes for ALL 18 DocumentTransactionKind values
        var seededKinds = await tenantDb.DocumentTypes.Select(d => d.TransactionKind).Distinct().ToListAsync();
        Assert.Equal(Enum.GetValues<DocumentTransactionKind>().Length, seededKinds.Count);

        // 4. Primary Masters: Taxes, Cess, Chart of Accounts, Walk-In Customer, Cash Supplier, Units, ItemTypes, Brand
        Assert.Equal(5, await tenantDb.TaxMasters.CountAsync());
        Assert.True(await tenantDb.CessMasters.CountAsync() >= 2);
        Assert.True(await tenantDb.LedgerGroups.CountAsync() >= 20);
        Assert.True(await tenantDb.Ledgers.AnyAsync(l => l.Code == "CASH"));
        Assert.True(await tenantDb.Ledgers.AnyAsync(l => l.Code == "SALES"));
        Assert.True(await tenantDb.Ledgers.AnyAsync(l => l.Code == "PURCHASE"));
        Assert.True(await tenantDb.Customers.AnyAsync(c => c.Code == "WALKIN"));
        Assert.True(await tenantDb.Suppliers.AnyAsync(s => s.Code == "CASH-SUP"));
        Assert.True(await tenantDb.UnitsOfMeasure.CountAsync() >= 6);
        Assert.Equal(4, await tenantDb.ItemTypes.CountAsync());
        Assert.True(await tenantDb.Brands.AnyAsync(b => b.Code == "GENERAL"));
        Assert.Equal(Enum.GetValues<DocumentTransactionKind>().Length, await tenantDb.ApprovalRules.CountAsync());

        // 5. Initial SuperAdmin policy value seeded
        var sizeEntry = await tenantDb.SettingEntries.FirstOrDefaultAsync(s => s.Key == "inventory.itemSizeEnabled");
        Assert.NotNull(sizeEntry);
        Assert.Equal("true", sizeEntry!.ValueJson);
    }

    [Fact]
    public void EfCoreMigrations_ExistForBothMasterAndTenantMySqlContexts()
    {
        using var master = new MasterDbContextFactory().CreateDbContext([]);
        using var tenant = new TenantDbContextFactory().CreateDbContext([]);

        Assert.NotEmpty(master.Database.GetMigrations());
        Assert.NotEmpty(tenant.Database.GetMigrations());
    }
}
