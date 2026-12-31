using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Master;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure;
using Ofa.Infrastructure.Persistence;
using Ofa.Infrastructure.Services;
using Xunit;

namespace Ofa.UnitTests;

public sealed class ErpTransactionsAndSyncTests
{
    private static (MasterDbContext Master, TenantDbContext Tenant, ITenantContext Ctx) CreateContexts()
    {
        var clock = new SystemUtcClock();
        var mOpt = new DbContextOptionsBuilder<MasterDbContext>().UseInMemoryDatabase($"m_{Guid.NewGuid()}").Options;
        var tOpt = new DbContextOptionsBuilder<TenantDbContext>().UseInMemoryDatabase($"t_{Guid.NewGuid()}").Options;
        var master = new MasterDbContext(mOpt, clock);
        var tenant = new TenantDbContext(tOpt, clock);
        master.Tenants.Add(new Tenant { TenantKey = "demo", CompanyName = "Demo", Status = TenantStatus.Active, MastersVersion = 1 });
        master.SaveChanges();
        return (master, tenant, new TenantResolutionState { TenantKey = "demo", UserId = 1, BranchId = 1 });
    }

    [Fact]
    public async Task MasterSync_BumpsVersions_AndReturnsIncrementalDeltas()
    {
        var (master, tenant, ctx) = CreateContexts();
        await using var _ = master;
        await using var __ = tenant;

        tenant.ItemCategories.Add(new ItemCategory { Code = "GEN", Name = "General" });
        tenant.UnitsOfMeasure.Add(new UnitOfMeasure { Code = "NOS", Name = "Numbers" });
        tenant.Items.Add(new Item { BranchId = 1, Code = "I1", Name = "Old Item", CategoryId = 1, BaseUnitId = 1, SyncVersion = 1 });
        await tenant.SaveChangesAsync();

        var syncSvc = new MasterSyncService(tenant, master, ctx);
        var manifest1 = await syncSvc.GetManifestAsync();
        Assert.True(manifest1.Entities.First(e => e.EntityName == "items").IsSafeToCacheFull);

        var newVer = await syncSvc.BumpEntityVersionAsync("items");
        tenant.Items.Add(new Item { BranchId = 1, Code = "I2", Name = "New Item", CategoryId = 1, BaseUnitId = 1, SyncVersion = newVer });
        await tenant.SaveChangesAsync();

        var delta = await syncSvc.GetDeltaAsync("items", sinceVersion: 1);
        Assert.False(delta.RequiresFullReload);
        Assert.Single(delta.Upserted);
    }

    [Fact]
    public async Task ApprovalService_RespectsOnOffToggle_AndAutoApproveThreshold()
    {
        var (master, tenant, _) = CreateContexts();
        await using var _ = master;
        await using var __ = tenant;

        var approvalSvc = new ApprovalService(tenant, new SystemUtcClock());

        // Rule disabled -> NotRequired
        tenant.ApprovalRules.Add(new ApprovalRule { TransactionKind = DocumentTransactionKind.Sales, IsApprovalRequired = false, IsActive = true });
        await tenant.SaveChangesAsync();
        Assert.Equal(DocumentApprovalStatus.NotRequired,
            await approvalSvc.EvaluateAndTrackAsync(DocumentTransactionKind.Sales, 1, 10, "INV/1", 5000m));

        // Rule enabled with auto-approve below 1000
        tenant.ApprovalRules.Add(new ApprovalRule { TransactionKind = DocumentTransactionKind.Purchase, IsApprovalRequired = true, AutoApproveBelowAmount = 1000m, IsActive = true });
        await tenant.SaveChangesAsync();
        Assert.Equal(DocumentApprovalStatus.Approved,
            await approvalSvc.EvaluateAndTrackAsync(DocumentTransactionKind.Purchase, 1, 11, "PUR/1", 500m));
        Assert.Equal(DocumentApprovalStatus.PendingApproval,
            await approvalSvc.EvaluateAndTrackAsync(DocumentTransactionKind.Purchase, 1, 12, "PUR/2", 2500m));
    }

    [Fact]
    public async Task EndToEnd_Purchase_Sales_AndReceiptVoucher_UpdatesStockLedgersAndAgeing()
    {
        var (master, tenant, _) = CreateContexts();
        await using var _ = master;
        await using var __ = tenant;

        tenant.Branches.Add(new Branch { CompanyId = 1, Code = "BR1", Name = "HO", StateCode = "32", IsActive = true });
        tenant.Godowns.Add(new Godown { BranchId = 1, Code = "GD1", Name = "Main", IsActive = true });
        tenant.FinancialYears.Add(new FinancialYear { Code = "2026-27", StartDate = new DateOnly(2026, 4, 1), EndDate = new DateOnly(2027, 3, 31), IsCurrent = true });

        tenant.LedgerGroups.AddRange(
            new LedgerGroup { Code = "ASSETS", Name = "Assets", Nature = AccountNature.Assets },
            new LedgerGroup { Code = "DEBTORS", Name = "Debtors", Nature = AccountNature.Assets },
            new LedgerGroup { Code = "CREDITORS", Name = "Creditors", Nature = AccountNature.Liabilities },
            new LedgerGroup { Code = "DUTIES", Name = "Duties", Nature = AccountNature.Liabilities },
            new LedgerGroup { Code = "SALES_GRP", Name = "Sales", Nature = AccountNature.Income, AffectsGrossProfit = true },
            new LedgerGroup { Code = "PURCHASE_GRP", Name = "Purchase", Nature = AccountNature.Expense, AffectsGrossProfit = true });
        await tenant.SaveChangesAsync();

        var cash = new Ledger { LedgerGroupId = 1, Code = "CASH", Name = "Cash" };
        var salesLed = new Ledger { LedgerGroupId = 5, Code = "SALES", Name = "Sales" };
        var purLed = new Ledger { LedgerGroupId = 6, Code = "PURCHASE", Name = "Purchase" };
        var cgst = new Ledger { LedgerGroupId = 4, Code = "CGST", Name = "CGST" };
        var sgst = new Ledger { LedgerGroupId = 4, Code = "SGST", Name = "SGST" };
        var igst = new Ledger { LedgerGroupId = 4, Code = "IGST", Name = "IGST" };
        var cess = new Ledger { LedgerGroupId = 4, Code = "CESS", Name = "CESS" };
        var cig = new Ledger { LedgerGroupId = 4, Code = "CIGCESS", Name = "CIGCESS" };
        var custLed = new Ledger { LedgerGroupId = 2, Code = "CUS-1", Name = "ABC Customer", EnableBillByBillAgeing = true };
        var supLed = new Ledger { LedgerGroupId = 3, Code = "SUP-1", Name = "XYZ Supplier", EnableBillByBillAgeing = true };
        tenant.Ledgers.AddRange(cash, salesLed, purLed, cgst, sgst, igst, cess, cig, custLed, supLed);
        await tenant.SaveChangesAsync();

        tenant.Customers.Add(new Customer { LedgerId = custLed.Id, Code = "C1", Name = "ABC Customer", StateCode = "32", CreditDays = 30 });
        tenant.Suppliers.Add(new Supplier { LedgerId = supLed.Id, Code = "S1", Name = "XYZ Supplier", StateCode = "32", CreditDays = 30 });
        tenant.TaxMasters.Add(new TaxMaster { Code = "GST18", Name = "18%", TotalRatePercent = 18m, CgstPercent = 9m, SgstPercent = 9m, IgstPercent = 18m });
        tenant.DocumentTypes.AddRange(
            new DocumentType { Code = "PUR", Name = "Purchase", TransactionKind = DocumentTransactionKind.Purchase, BranchId = 1, Prefix = "PUR/", IsActive = true },
            new DocumentType { Code = "INV", Name = "Sales", TransactionKind = DocumentTransactionKind.Sales, BranchId = 1, Prefix = "INV/", IsActive = true },
            new DocumentType { Code = "REC", Name = "Receipt", TransactionKind = DocumentTransactionKind.ReceiptVoucher, BranchId = 1, Prefix = "REC/", IsActive = true });
        await tenant.SaveChangesAsync();

        var item = new Item { BranchId = 1, Code = "ITM1", Name = "Widget", CategoryId = 1, BaseUnitId = 1, TaxMasterId = 1, PurchaseRate = 100m, SalesRate = 200m };
        tenant.Items.Add(item);
        await tenant.SaveChangesAsync();

        var txService = new TransactionService(
            tenant,
            new DocumentNumberingService(tenant),
            new ApprovalService(tenant, new SystemUtcClock()),
            new PostingService(tenant),
            new BranchSyncEngine(tenant));

        // 1. Purchase 10 qty @ 100 + 18% GST = 1180
        var pur = await txService.CreatePurchaseAsync(new CreatePurchaseRequest(
            1, 1, 1, false, new DateOnly(2026, 12, 28), "SUP-99", 1, 1, "Credit", 0m, 0m, "Stock in",
            [new PurchaseLineInput(item.Id, 1, "B1", null, 10m, 0m, 100m, 250m, 200m, 0m)]), userId: 1);
        Assert.Equal(1180m, pur.GrandTotal);
        Assert.True(pur.IsPosted);

        // 2. Sell 4 qty @ 200 + 18% GST = 944 (Credit -> creates Receivable BillAgeing)
        var sale = await txService.CreateSalesAsync(new CreateSalesRequest(
            1, 2, 1, null, false, new DateOnly(2026, 12, 28), 1, 1, null, "Credit", null, 0m, 0m, false, "Sale",
            [new SalesLineInput(item.Id, 1, "B1", 4m, 0m, 200m, 0m)]), userId: 1);
        Assert.Equal(944m, sale.GrandTotal);

        var stockBal = await tenant.ItemStockBalances.FirstAsync(s => s.ItemId == item.Id && s.BatchNo == "B1");
        Assert.Equal(6m, stockBal.AvailableQuantity); // 10 - 4 = 6

        var ageing = await tenant.BillAgeings.FirstAsync(a => a.SourceType == "Sales" && a.SourceDocumentId == sale.Id);
        Assert.Equal(944m, ageing.PendingAmount);

        // 3. Receipt Voucher settles 944 against that Sales bill
        var receipt = await txService.CreateVoucherAsync(new CreateVoucherRequest(
            1, 3, 1, VoucherType.Receipt, new DateOnly(2026, 12, 28), "CASH-REC", null, null, "Settled",
            [
                new VoucherLineInput(cash.Id, null, 944m, 0m, "Cash received"),
                new VoucherLineInput(custLed.Id, null, 0m, 944m, "Customer settlement")
            ],
            [new AgeingAllocationInput(ageing.Id, 944m)]), userId: 1);

        Assert.True(receipt.IsPosted);
        var updatedAgeing = await tenant.BillAgeings.FirstAsync(a => a.Id == ageing.Id);
        Assert.True(updatedAgeing.IsFullySettled);
        Assert.Equal(0m, updatedAgeing.PendingAmount);

        // 4. Verify total accounting debits == total credits
        var totalDr = await tenant.LedgerBalances.SumAsync(b => b.TotalDebit);
        var totalCr = await tenant.LedgerBalances.SumAsync(b => b.TotalCredit);
        Assert.Equal(totalDr, totalCr);
    }
}
