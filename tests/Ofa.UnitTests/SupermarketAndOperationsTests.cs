using Microsoft.EntityFrameworkCore;
using Ofa.Application.DTOs;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;
using Ofa.Infrastructure.Services;
using Xunit;

namespace Ofa.UnitTests;

public sealed class SupermarketAndOperationsTests
{
    private static TenantDbContext CreateDb()
    {
        var opt = new DbContextOptionsBuilder<TenantDbContext>().UseInMemoryDatabase($"mkt_{Guid.NewGuid()}").Options;
        return new TenantDbContext(opt, new SystemUtcClock());
    }

    private static async Task<(long Cust1Id, long Cust2Id, long Item1Id, long Item2Id, long Item3Id)> SeedStoreAsync(TenantDbContext db)
    {
        db.Branches.Add(new Branch { CompanyId = 1, Code = "BR1", Name = "Supermarket Tower", StateCode = "32", IsActive = true });
        db.Godowns.AddRange(
            new Godown { BranchId = 1, Code = "FL1", Name = "Floor 1 Groceries" },
            new Godown { BranchId = 1, Code = "FL2", Name = "Floor 2 Garments" },
            new Godown { BranchId = 1, Code = "FL4", Name = "Floor 4 Electronics" });
        db.FinancialYears.Add(new FinancialYear { Code = "2026-27", StartDate = new DateOnly(2026, 4, 1), EndDate = new DateOnly(2027, 3, 31), IsCurrent = true });

        var grpA = new LedgerGroup { Code = "ASSETS", Name = "Assets", Nature = AccountNature.Assets };
        var grpD = new LedgerGroup { Code = "DEBTORS", Name = "Debtors", Nature = AccountNature.Assets };
        var grpL = new LedgerGroup { Code = "DUTIES", Name = "Duties", Nature = AccountNature.Liabilities };
        var grpI = new LedgerGroup { Code = "SALES_GRP", Name = "Sales", Nature = AccountNature.Income, AffectsGrossProfit = true };
        var grpE = new LedgerGroup { Code = "PURCHASE_GRP", Name = "Purchase", Nature = AccountNature.Expense, AffectsGrossProfit = true };
        db.LedgerGroups.AddRange(grpA, grpD, grpL, grpI, grpE);
        await db.SaveChangesAsync();

        var cash = new Ledger { LedgerGroupId = grpA.Id, Code = "CASH", Name = "Cash" };
        var sales = new Ledger { LedgerGroupId = grpI.Id, Code = "SALES", Name = "Sales" };
        var pur = new Ledger { LedgerGroupId = grpE.Id, Code = "PURCHASE", Name = "Purchase" };
        var cgst = new Ledger { LedgerGroupId = grpL.Id, Code = "CGST", Name = "CGST" };
        var sgst = new Ledger { LedgerGroupId = grpL.Id, Code = "SGST", Name = "SGST" };
        var igst = new Ledger { LedgerGroupId = grpL.Id, Code = "IGST", Name = "IGST" };
        var cess = new Ledger { LedgerGroupId = grpL.Id, Code = "CESS", Name = "CESS" };
        var cig = new Ledger { LedgerGroupId = grpL.Id, Code = "CIGCESS", Name = "CIGCESS" };
        var c1Led = new Ledger { LedgerGroupId = grpD.Id, Code = "CUS-WALK", Name = "Walk-in", EnableBillByBillAgeing = true };
        var c2Led = new Ledger { LedgerGroupId = grpD.Id, Code = "CUS-CORP", Name = "Corporate GST", EnableBillByBillAgeing = true };
        db.Ledgers.AddRange(cash, sales, pur, cgst, sgst, igst, cess, cig, c1Led, c2Led);
        await db.SaveChangesAsync();

        var cust1 = new Customer { LedgerId = c1Led.Id, Code = "WALK", Name = "Personal Customer", StateCode = "32" };
        var cust2 = new Customer { LedgerId = c2Led.Id, Code = "CORP", Name = "Corporate Buyer", Gstin = "32AAAAA0000A1Z5", StateCode = "32", CreditDays = 15 };
        db.Customers.AddRange(cust1, cust2);

        db.TaxMasters.Add(new TaxMaster { Code = "GST18", Name = "18%", TotalRatePercent = 18m, CgstPercent = 9m, SgstPercent = 9m, IgstPercent = 18m });
        db.DocumentTypes.AddRange(
            new DocumentType { Code = "INV", Name = "Sales", TransactionKind = DocumentTransactionKind.Sales, BranchId = 1, Prefix = "INV/", IsActive = true },
            new DocumentType { Code = "TRF", Name = "Transfer", TransactionKind = DocumentTransactionKind.StockTransfer, BranchId = 1, Prefix = "TRF/", IsActive = true },
            new DocumentType { Code = "PRD", Name = "Prod", TransactionKind = DocumentTransactionKind.ProductionEntry, BranchId = 1, Prefix = "PRD/", IsActive = true });

        var i1 = new Item { BranchId = 1, Code = "GRO1", Name = "Basmati Rice", CategoryId = 1, BaseUnitId = 1, TaxMasterId = 1, PurchaseRate = 80m, SalesRate = 100m };
        var i2 = new Item { BranchId = 1, Code = "GAR1", Name = "Cotton Shirt", CategoryId = 1, BaseUnitId = 1, TaxMasterId = 1, PurchaseRate = 400m, SalesRate = 600m };
        var i3 = new Item { BranchId = 1, Code = "ELC1", Name = "Smart Kettle", CategoryId = 1, BaseUnitId = 1, TaxMasterId = 1, PurchaseRate = 1200m, SalesRate = 1500m };
        db.Items.AddRange(i1, i2, i3);
        await db.SaveChangesAsync();

        return (cust1.Id, cust2.Id, i1.Id, i2.Id, i3.Id);
    }

    [Fact]
    public async Task SixFloor_SupermarketToken_MergesAllFloorsIntoOneBill_AndSupportsSelectiveSplit()
    {
        await using var db = CreateDb();
        var (cust1Id, cust2Id, riceId, shirtId, kettleId) = await SeedStoreAsync(db);
        var clock = new SystemUtcClock();
        var tx = new TransactionService(db, new DocumentNumberingService(db), new ApprovalService(db, clock), new PostingService(db), new BranchSyncEngine(db));
        var tokenSvc = new SupermarketTokenService(db, tx, clock);

        // Scenario A: 1 customer shops across Floor 1, Floor 2, Floor 4 -> merges into 1 single bill
        var tokA = await tokenSvc.OpenOrGetTokenAsync(new OpenTokenRequest(1, "TKN-6F-A", TokenCaptureMethod.QrSlip, cust1Id, "Arun", "9999999999", null));
        await tokenSvc.AddFloorItemsAsync(tokA.TokenCode, new AddTokenFloorItemsRequest(1, "FL-1", "Floor 1 Groceries", 1, null, [new AddTokenLineInput(riceId, 2m)]));
        await tokenSvc.AddFloorItemsAsync(tokA.TokenCode, new AddTokenFloorItemsRequest(1, "FL-2", "Floor 2 Garments", 2, null, [new AddTokenLineInput(shirtId, 1m)]));
        var consolidated = await tokenSvc.AddFloorItemsAsync(tokA.TokenCode, new AddTokenFloorItemsRequest(1, "FL-4", "Floor 4 Electronics", 3, null, [new AddTokenLineInput(kettleId, 1m)]));

        Assert.Equal(3, consolidated.FloorSummaries.Count);
        Assert.Equal(2300m, consolidated.GrandRemainingTotal); // 200 + 600 + 1500

        var mergedInvoice = await tokenSvc.CheckoutMergeAllAsync(tokA.TokenCode, new TokenMergeCheckoutRequest(1, 1, 1, cust1Id, 1, "Cash"), userId: 1);
        Assert.Equal(3, mergedInvoice.Lines.Count);
        Assert.Equal(2714m, mergedInvoice.GrandTotal); // 2300 + 18% GST = 2714

        // Scenario B: Customer splits Floor 1+2 (Personal Cash) and Floor 4 (Corporate GST Credit)
        var tokB = await tokenSvc.OpenOrGetTokenAsync(new OpenTokenRequest(1, "TKN-6F-B", TokenCaptureMethod.RfidBasket, null, "Meera", null, "BASKET-99"));
        await tokenSvc.AddFloorItemsAsync(tokB.TokenCode, new AddTokenFloorItemsRequest(1, "FL-1", "Floor 1", 1, null, [new AddTokenLineInput(riceId, 1m)]));
        await tokenSvc.AddFloorItemsAsync(tokB.TokenCode, new AddTokenFloorItemsRequest(1, "FL-2", "Floor 2", 2, null, [new AddTokenLineInput(shirtId, 1m)]));
        await tokenSvc.AddFloorItemsAsync(tokB.TokenCode, new AddTokenFloorItemsRequest(1, "FL-4", "Floor 4", 3, null, [new AddTokenLineInput(kettleId, 1m)]));

        var splitBills = await tokenSvc.CheckoutSplitAsync(tokB.TokenCode, new TokenSplitCheckoutRequest(
            1, 1, 1, 1,
            [
                new TokenSplitGroupInput("Personal Cash", cust1Id, "Cash", FloorCodes: ["FL-1", "FL-2"]),
                new TokenSplitGroupInput("Company GST", cust2Id, "Credit", FloorCodes: ["FL-4"])
            ]), userId: 1);

        Assert.Equal(2, splitBills.Count);
        Assert.Equal(2, splitBills[0].Lines.Count);
        Assert.Single(splitBills[1].Lines);

        var afterSplit = await tokenSvc.GetConsolidatedAsync(1, tokB.TokenCode);
        Assert.Equal(ShoppingTokenStatus.Completed, afterSplit.Status);
        Assert.Equal(0m, afterSplit.GrandRemainingTotal);
    }

    [Fact]
    public async Task StockTransfer_And_BomProduction_UpdateStockWithExactUnitCost()
    {
        await using var db = CreateDb();
        var (_, _, rawId, _, finishedId) = await SeedStoreAsync(db);
        var clock = new SystemUtcClock();
        var posting = new PostingService(db);
        var tx = new TransactionService(db, new DocumentNumberingService(db), new ApprovalService(db, clock), posting, new BranchSyncEngine(db));
        var ops = new OperationsService(db, tx, new DocumentNumberingService(db), posting, clock);

        // Seed 10 raw units into Godown 1
        await posting.AdjustStockAsync(1, 1, 1, rawId, "", null, new DateOnly(2026, 12, 1), "Opening", 1, "OP/1", 10m, 0m, 80m);

        // Transfer 4 raw units from Godown 1 -> Godown 2
        await ops.CreateStockTransferAsync(new CreateStockTransferRequest(
            1, 2, 1, new DateOnly(2026, 12, 5), 1, 1, 2, "Move to Floor 2",
            [new StockTransferLineInput(rawId, "", 4m, 80m)]), userId: 1);

        var g1Bal = await db.ItemStockBalances.FirstAsync(s => s.GodownId == 1 && s.ItemId == rawId);
        var g2Bal = await db.ItemStockBalances.FirstAsync(s => s.GodownId == 2 && s.ItemId == rawId);
        Assert.Equal(6m, g1Bal.AvailableQuantity);
        Assert.Equal(4m, g2Bal.AvailableQuantity);

        // Create BOM: 2 raw units -> 1 finished unit
        var bom = await ops.CreateBomAsync(new CreateBomRequest("BOM-1", "Assembly", finishedId, 1m, [new BomMaterialInput(rawId, 2m)]));
        var prod = await ops.PostProductionEntryAsync(new CreateProductionEntryRequest(
            1, 3, 1, bom.Id, new DateOnly(2026, 12, 10), 1, 3, 2m, "BATCH-P1"), userId: 1);

        Assert.True(prod.IsPosted);
        Assert.Equal(320m, prod.TotalMaterialCost); // 4 raw * 80
        Assert.Equal(160m, prod.UnitProductionCost); // 320 / 2 produced
    }
}
