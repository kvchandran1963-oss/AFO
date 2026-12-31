using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;
using Ofa.Infrastructure.Services;
using Xunit;

namespace Ofa.UnitTests;

public sealed class Batch4CommercialAndProductionTests
{
    private static async Task<TenantDbContext> CreateSeededAsync()
    {
        var clock = new SystemUtcClock();
        var opt = new DbContextOptionsBuilder<TenantDbContext>()
            .UseInMemoryDatabase($"b4_{Guid.NewGuid()}")
            .Options;
        var db = new TenantDbContext(opt, clock);

        db.Companies.Add(new Company { Code = "CO1", Name = "OFA Trading", StateCode = "32" });
        db.Branches.Add(new Branch { CompanyId = 1, Code = "BR1", Name = "HO", StateCode = "32", IsActive = true });
        db.Godowns.Add(new Godown { BranchId = 1, Code = "GD1", Name = "Main Store", IsActive = true });
        db.FinancialYears.Add(new FinancialYear { Code = "2026-27", StartDate = new DateOnly(2026, 4, 1), EndDate = new DateOnly(2027, 3, 31), IsCurrent = true });
        await db.SaveChangesAsync();

        await DefaultChartOfAccountsSeeder.SeedAsync(db);

        var debtorsGrp = await db.LedgerGroups.FirstAsync(g => g.Code == "DEBTORS");
        var custLed = new Ledger { LedgerGroupId = debtorsGrp.Id, Code = "CUS1", Name = "Metro Mart" };
        db.Ledgers.Add(custLed);
        await db.SaveChangesAsync();

        db.Customers.Add(new Customer { LedgerId = custLed.Id, Code = "C1", Name = "Metro Mart", StateCode = "32" });
        db.TaxMasters.Add(new TaxMaster { Code = "GST18", Name = "GST 18%", TotalRatePercent = 18m, CgstPercent = 9m, SgstPercent = 9m, IgstPercent = 18m });
        db.DocumentTypes.AddRange(
            new DocumentType { Code = "QTN", Name = "Quotation", TransactionKind = DocumentTransactionKind.SalesQuotation, BranchId = 1, Prefix = "QTN", Separator = "/", PaddingLength = 5, IsActive = true },
            new DocumentType { Code = "INV", Name = "Invoice", TransactionKind = DocumentTransactionKind.Sales, BranchId = 1, Prefix = "INV", Separator = "/", PaddingLength = 5, IsActive = true },
            new DocumentType { Code = "ISS", Name = "Material Issue", TransactionKind = DocumentTransactionKind.ProductionEntry, BranchId = 1, Prefix = "ISS", Separator = "/", PaddingLength = 5, IsActive = true });

        db.ItemCategories.Add(new ItemCategory { Code = "CAT1", Name = "Groceries" });
        db.UnitsOfMeasure.AddRange(
            new UnitOfMeasure { Code = "NOS", Name = "Numbers" },
            new UnitOfMeasure { Code = "BOX", Name = "Box of 12" });
        await db.SaveChangesAsync();

        db.Items.AddRange(
            new Item { BranchId = 1, Code = "TEA", Name = "Tea Pack", CategoryId = 1, BaseUnitId = 1, TaxMasterId = 1, PurchaseRate = 80m, SalesRate = 100m },
            new Item { BranchId = 1, Code = "SUG", Name = "Sugar 1Kg", CategoryId = 1, BaseUnitId = 1, TaxMasterId = 1, PurchaseRate = 40m, SalesRate = 50m });
        await db.SaveChangesAsync();

        return db;
    }

    [Fact]
    public async Task Quotation_ConvertsToInvoice_DeliveryNote_And_Loadsheet_WorkCleanly()
    {
        await using var db = await CreateSeededAsync();
        var clock = new SystemUtcClock();
        var numbering = new DocumentNumberingService(db);
        var posting = new PostingService(db);
        var batch = new BatchStockService(db, clock);
        var tx = new TransactionService(db, numbering, new ApprovalService(db, clock), posting, new BranchSyncEngine(db), batch);
        var extras = new CommercialAndProductionExtrasService(db, numbering, tx, batch, clock);

        await batch.RecordInwardAsync(1, 1, 1, 1, "B1", null, null, new DateOnly(2026, 12, 1), "Opening", 1, "OP/1", 20m, 80m);

        // 1. Create Quotation -> Convert to Sales Invoice
        var q = await extras.CreateQuotationAsync(new CreateQuotationRequest(
            1, 1, 1, new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 31), 1, 1, "Quote for Tea",
            [new SalesOrderLineInput(1, 4m, 100m, 0m)]), userId: 1);
        Assert.Equal(472m, q.GrandTotal);

        var inv = await extras.ConvertQuotationToSalesAsync(q.Id, documentTypeId: 2, financialYearId: 1, "Cash", userId: 1);
        Assert.Equal(472m, inv.GrandTotal);
        Assert.Equal("Converted", (await db.SalesQuotations.FirstAsync(x => x.Id == q.Id)).Status);

        // 2. Delivery Note deducts outward stock + Van Loadsheet groups invoices
        var dn = await extras.CreateDeliveryNoteAsync(new CreateDeliveryNoteRequest(
            1, 1, 1, new DateOnly(2026, 12, 21), 1, 1, null, "KL07AA1234", "Kochi Depot", "Fragile",
            [new DeliveryNoteLineInput(1, "B1", 3m, 80m)]), userId: 1);
        Assert.Single(dn.Lines);
        Assert.Equal(13m, (await db.ItemStockBalances.FirstAsync(s => s.ItemId == 1 && s.BatchNo == "B1")).AvailableQuantity); // 20 - 4 - 3 = 13

        var ls = await extras.CreateLoadsheetAsync(new CreateLoadsheetRequest(
            1, new DateOnly(2026, 12, 21), "Ernakulam Route", "Suresh", "KL07AA1234", null,
            [new LoadsheetInvoiceInput(inv.Id, 2, "Leave at gate")]), userId: 1);
        Assert.Equal(2, ls.TotalPackages);
        Assert.Equal(472m, ls.TotalLoadValue);
    }

    [Fact]
    public async Task PriceListPrecedence_MultiUom_KitDeduction_JobCards_And_MaterialIssue_Work()
    {
        await using var db = await CreateSeededAsync();
        var clock = new SystemUtcClock();
        var numbering = new DocumentNumberingService(db);
        var posting = new PostingService(db);
        var batch = new BatchStockService(db, clock);
        var tx = new TransactionService(db, numbering, new ApprovalService(db, clock), posting, new BranchSyncEngine(db), batch);
        var extras = new CommercialAndProductionExtrasService(db, numbering, tx, batch, clock);

        await batch.RecordInwardAsync(1, 1, 1, 1, "B1", null, null, new DateOnly(2026, 12, 1), "Opening", 1, "OP/1", 50m, 80m);
        await batch.RecordInwardAsync(1, 1, 1, 2, "B2", null, null, new DateOnly(2026, 12, 1), "Opening", 2, "OP/2", 50m, 40m);

        // Multi-UOM: 1 Box = 12 NOS
        db.ItemUnitConversions.Add(new ItemUnitConversion { ItemId = 1, SecondaryUnitId = 2, ConversionFactorToBase = 12m, IsActive = true });
        await db.SaveChangesAsync();

        // Category Price List (95/NOS) vs Customer Price List (88/NOS) -> Customer must win
        await extras.UpsertPriceListAsync(new UpsertPriceListRequest(null, "CAT-PL", "Grocery Deal", "Category", null, 1, null, null,
            [new PriceListItemInput(1, 1m, 95m, 0m)]));
        await extras.UpsertPriceListAsync(new UpsertPriceListRequest(null, "VIP-PL", "Metro Mart VIP", "Customer", 1, null, null, null,
            [new PriceListItemInput(1, 1m, 88m, 5m)]));

        var resolvedBox = await extras.ResolveEffectivePriceAsync(itemId: 1, customerId: 1, quantity: 2m, secondaryUnitId: 2, new DateOnly(2026, 12, 28));
        Assert.Equal(88m * 12m, resolvedBox.EffectiveUnitRate); // Customer price * 12 box factor
        Assert.Equal(5m, resolvedBox.DiscountPercent);

        // Kit Bundle: 2 Tea + 3 Sugar -> Selling 2 Kits deducts 4 Tea & 6 Sugar
        var kit = await extras.CreateKitBundleAsync(new CreateKitBundleRequest(
            "COMBO-1", "Festival Pack", 320m, 1, true,
            [new KitBundleComponentInput(1, 2m), new KitBundleComponentInput(2, 3m)]));
        await extras.DeductKitComponentsAsync(kit.Id, 1, 1, 1, kitQuantity: 2m, new DateOnly(2026, 12, 28), "INV/KIT1", userId: 1);

        Assert.Equal(46m, (await db.ItemStockBalances.FirstAsync(s => s.ItemId == 1)).AvailableQuantity);
        Assert.Equal(44m, (await db.ItemStockBalances.FirstAsync(s => s.ItemId == 2)).AvailableQuantity);

        // Production Job Card + Material Issue
        var jc = await extras.CreateJobCardAsync(new CreateJobCardRequest(1, new DateOnly(2026, 12, 28), 1, null, null, 10m, "Ramesh", "Shift A"), userId: 1);
        var updatedJc = await extras.AdvanceJobCardAsync(jc.Id, new AdvanceJobCardStageRequest("Finished", "Completed", 9.5m, 0.5m));
        Assert.Equal("Completed", updatedJc.Status);

        var mi = await extras.IssueMaterialsAsync(new CreateMaterialIssueRequest(
            1, 3, 1, new DateOnly(2026, 12, 28), 1, jc.Id, "Floor-1 Packing", "For JC",
            [new MaterialIssueLineInput(1, "B1", 6m)]), userId: 1);
        Assert.Equal(480m, mi.TotalCost);
        Assert.Equal(40m, (await db.ItemStockBalances.FirstAsync(s => s.ItemId == 1)).AvailableQuantity);
    }
}
