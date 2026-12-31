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

public sealed class FinancialYearControlAndOperationsTests
{
    private static async Task<TenantDbContext> CreateSeededTenantAsync()
    {
        var clock = new SystemUtcClock();
        var opt = new DbContextOptionsBuilder<TenantDbContext>()
            .UseInMemoryDatabase($"fy_ctrl_{Guid.NewGuid()}")
            .Options;
        var db = new TenantDbContext(opt, clock);

        db.Companies.Add(new Company { Code = "CO1", Name = "Malabar Traders", StateCode = "32" });
        db.Branches.Add(new Branch { CompanyId = 1, Code = "BR1", Name = "HO", StateCode = "32", IsActive = true });
        db.Godowns.Add(new Godown { BranchId = 1, Code = "GD1", Name = "Main Store", IsActive = true });
        db.FinancialYears.Add(new FinancialYear
        {
            Code = "2026-27",
            StartDate = new DateOnly(2026, 4, 1),
            EndDate = new DateOnly(2027, 3, 31),
            IsCurrent = true,
            InvoicePrefixCode = "26-27"
        });
        await db.SaveChangesAsync();

        await DefaultChartOfAccountsSeeder.SeedAsync(db);

        var bankGrp = await db.LedgerGroups.FirstAsync(g => g.Code == "BANK_GRP");
        var debtorsGrp = await db.LedgerGroups.FirstAsync(g => g.Code == "DEBTORS");
        db.Ledgers.AddRange(
            new Ledger { LedgerGroupId = bankGrp.Id, Code = "HDFC", Name = "HDFC Bank" },
            new Ledger { LedgerGroupId = debtorsGrp.Id, Code = "CUST1", Name = "Arun Traders" });

        db.DocumentTypes.AddRange(
            new DocumentType { Code = "INV", Name = "Sales Invoice", TransactionKind = DocumentTransactionKind.Sales, BranchId = 1, Prefix = "INV", Separator = "/", PaddingLength = 5, ResetPerFinancialYear = true, IsActive = true },
            new DocumentType { Code = "VCH", Name = "Voucher", TransactionKind = DocumentTransactionKind.JournalVoucher, BranchId = 1, Prefix = "VCH", Separator = "-", PaddingLength = 5, ResetPerFinancialYear = true, IsActive = true },
            new DocumentType { Code = "STK", Name = "Stock Adj", TransactionKind = DocumentTransactionKind.StockJournal, BranchId = 1, Prefix = "STK", Separator = "/", PaddingLength = 5, ResetPerFinancialYear = true, IsActive = true });

        db.ItemCategories.Add(new ItemCategory { Code = "GEN", Name = "General" });
        db.UnitsOfMeasure.Add(new UnitOfMeasure { Code = "NOS", Name = "Numbers" });
        db.Items.Add(new Item { BranchId = 1, Code = "I1", Name = "Cotton Shirt", CategoryId = 1, BaseUnitId = 1, PurchaseRate = 200m, LandingCost = 200m, SalesRate = 350m });
        await db.SaveChangesAsync();

        return db;
    }

    [Fact]
    public async Task SplitByDate_Supports_DelayedOpeningSync_And_NumberingResetVsContinue()
    {
        await using var db = await CreateSeededTenantAsync();
        var clock = new SystemUtcClock();
        var posting = new PostingService(db);
        var batch = new BatchStockService(db, clock);
        var numbering = new DocumentNumberingService(db);
        var ctrl = new FinancialControlService(db, posting, batch, numbering, clock);

        // Enable FY prefix code in document numbering (e.g. 26-27/INV/00001 -> 27-28/INV/00001)
        db.SettingEntries.Add(new SettingEntry { Key = "documents.includeFyCodeInNumber", Scope = SettingScope.Company, ValueJson = "true" });
        await db.SaveChangesAsync();

        var fy1 = await db.FinancialYears.FirstAsync(f => f.Code == "2026-27");
        var numFy1A = await numbering.IssueNextNumberAsync(1, 1, fy1.Id);
        Assert.Equal("26-27/INV/00001", numFy1A.FormattedNumber);

        // Seed 2026-27 activity: 10 units stock @ 200 = 2000; Sales 5000 Dr Cash / Cr Sales
        await batch.RecordInwardAsync(1, 1, fy1.Id, 1, "B1", null, null, new DateOnly(2027, 2, 10), "Purchase", 1, "PUR/1", 10m, 200m);
        var cashId = (await db.Ledgers.FirstAsync(l => l.Code == "CASH")).Id;
        var salesId = (await db.Ledgers.FirstAsync(l => l.Code == "SALES")).Id;
        var rentGrpId = (await db.LedgerGroups.FirstAsync(g => g.Code == "IND_EXP")).Id;
        var rentLed = new Ledger { LedgerGroupId = rentGrpId, Code = "RENT", Name = "Rent" };
        db.Ledgers.Add(rentLed);
        await db.SaveChangesAsync();

        await posting.PostLedgerEntriesAsync(1, fy1.Id, new DateOnly(2027, 3, 20), "Sales", 10, "26-27/INV/00001", "FY1 sale",
            [(cashId, null, 5000m, 0m), (salesId, null, 0m, 5000m)]);

        // Cutoff-date split on April 1 WITHOUT opening sync yet (provisional start!)
        var (fy2, syncBefore) = await ctrl.TransitionFinancialYearAsync(new StartFinancialYearTransitionRequest(
            FinancialYearSplitMode.SplitByDate,
            "2027-28",
            new DateOnly(2027, 4, 1),
            new DateOnly(2028, 3, 31),
            CutoffDate: new DateOnly(2027, 4, 1),
            InvoicePrefixCode: "27-28",
            DeferOpeningSync: true,
            IncludeOpeningBalances: true,
            IncludeOpeningStock: true,
            LockPriorYear: false,
            ResetDocumentNumbers: true), userId: 1);

        Assert.Null(syncBefore);
        Assert.Equal(FyOpeningSyncStatus.PendingSync, fy2.OpeningSyncStatus);

        // New FY invoice numbering resets cleanly to 00001 with new year code
        var numFy2A = await numbering.IssueNextNumberAsync(1, 1, fy2.Id);
        Assert.Equal("27-28/INV/00001", numFy2A.FormattedNumber);

        // Days later, auditor posts a late 2026-27 Rent expense of 1000 on 2027-03-31 (prior year still unlocked!)
        await posting.PostLedgerEntriesAsync(1, fy1.Id, new DateOnly(2027, 3, 31), "Voucher", 20, "VCH-99", "Late Audit Rent",
            [(rentLed.Id, null, 1000m, 0m), (cashId, null, 0m, 1000m)]);

        // Now user clicks "Sync Opening Now" -> Net profit = 5000 - 1000 = 4000, Cash opening = 4000 Dr, Stock = 2000
        var delayedSync = await ctrl.SyncOpeningFromPreviousYearAsync(fy2.Id, new SyncFyOpeningRequest(
            IncludeOpeningBalances: true,
            IncludeOpeningStock: true,
            LockPriorYear: true), userId: 1);

        Assert.Equal(FyOpeningSyncStatus.Synced, delayedSync.OpeningSyncStatus);
        Assert.Equal(4000m, delayedSync.NetProfitTransferred);
        Assert.Equal(2000m, delayedSync.TotalOpeningStockValue);
        Assert.True((await db.FinancialYears.FirstAsync(f => f.Id == fy1.Id)).IsClosed);

        var updatedCash = await db.Ledgers.FirstAsync(l => l.Id == cashId);
        Assert.Equal(4000m, updatedCash.OpeningBalance);
        Assert.Equal("Dr", updatedCash.OpeningBalanceType);

        // Now test ContinueWithoutSplit with continuous numbering (no reset, no opening sync)
        var (fy3, contSync) = await ctrl.TransitionFinancialYearAsync(new StartFinancialYearTransitionRequest(
            FinancialYearSplitMode.ContinueWithoutSplit,
            "2028-29",
            new DateOnly(2028, 4, 1),
            new DateOnly(2029, 3, 31),
            ResetDocumentNumbers: false), userId: 1);

        Assert.Null(contSync);
        Assert.Equal(FyOpeningSyncStatus.NotRequired, fy3.OpeningSyncStatus);
        Assert.False((await db.FinancialYears.FirstAsync(f => f.Id == fy2.Id)).IsClosed);

        var cont1 = await numbering.IssueNextNumberAsync(1, 1, fy2.Id);
        var cont2 = await numbering.IssueNextNumberAsync(1, 1, fy3.Id);
        Assert.Equal(1, cont1.SequenceNumber);
        Assert.Equal(2, cont2.SequenceNumber); // Continued without resetting!
    }

    [Fact]
    public async Task ChequeRegister_PhysicalStock_Daybook_And_CashBankBook_WorkEndToEnd()
    {
        await using var db = await CreateSeededTenantAsync();
        var clock = new SystemUtcClock();
        var posting = new PostingService(db);
        var batch = new BatchStockService(db, clock);
        var numbering = new DocumentNumberingService(db);
        var ctrl = new FinancialControlService(db, posting, batch, numbering, clock);
        var reports = new AccountingReportsService(db);

        var bankId = (await db.Ledgers.FirstAsync(l => l.Code == "HDFC")).Id;
        var custId = (await db.Ledgers.FirstAsync(l => l.Code == "CUST1")).Id;

        // 1. Cheque Received -> Clear -> Bounce reversal
        var chq = await ctrl.RecordChequeAsync(new RecordChequeRequest(
            1, 1, ChequeDirection.Received, "CHQ-8899", new DateOnly(2026, 12, 20), "SBI", bankId, custId, 2500m, "PDC"), userId: 1);
        Assert.Equal(ChequeStatus.Pending, chq.Status);

        var cleared = await ctrl.ClearChequeAsync(chq.Id, new DateOnly(2026, 12, 25), voucherDocTypeId: 2, userId: 1);
        Assert.Equal(ChequeStatus.Cleared, cleared.Status);
        Assert.NotNull(cleared.VoucherId);

        var cbAfterClear = await reports.GetCashBankBookAsync(1, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));
        Assert.Equal(2500m, cbAfterClear.Accounts.First(a => a.LedgerId == bankId).ClosingBalance);

        var bounced = await ctrl.BounceChequeAsync(chq.Id, new DateOnly(2026, 12, 28), voucherDocTypeId: 2, "Insufficient funds", userId: 1);
        Assert.Equal(ChequeStatus.Bounced, bounced.Status);
        Assert.NotNull(bounced.ReversalVoucherId);

        var cbAfterBounce = await reports.GetCashBankBookAsync(1, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));
        Assert.Equal(0m, cbAfterBounce.Accounts.First(a => a.LedgerId == bankId).ClosingBalance);

        // 2. Physical Stock variance & Daybook check
        await batch.RecordInwardAsync(1, 1, 1, 1, "B1", null, null, new DateOnly(2026, 12, 1), "Opening", 1, "OP/1", 10m, 200m);
        var phys = await ctrl.PostStockAdjustmentAsync(new CreateStockAdjustmentRequest(
            1, 3, 1, 1, new DateOnly(2026, 12, 28), StockAdjustmentKind.PhysicalStock, "Year-end audit count",
            [new StockAdjustmentLineInput(1, "B1", CountedOrDeltaQuantity: 8m)]), userId: 1);

        Assert.Equal(-2m, phys.Lines.First().VarianceQuantity);
        Assert.Equal(400m, phys.TotalValue);
        var bal = await db.ItemStockBalances.FirstAsync(s => s.ItemId == 1 && s.BatchNo == "B1");
        Assert.Equal(8m, bal.AvailableQuantity);
        Assert.Equal(200m, (await db.Items.FirstAsync(i => i.Id == 1)).PurchaseRate); // Purchase rate untouched!

        var daybook = await reports.GetDaybookAsync(1, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));
        Assert.Equal(daybook.TotalDebit, daybook.TotalCredit);
        Assert.True(daybook.Entries.Count >= 4);
    }

    [Fact]
    public async Task Dashboard_Brs_ItemProfit_And_Gstr2bMatch_WorkEndToEnd()
    {
        await using var db = await CreateSeededTenantAsync();
        var clock = new SystemUtcClock();
        var posting = new PostingService(db);
        var reports = new AccountingReportsService(db);

        var bankId = (await db.Ledgers.FirstAsync(l => l.Code == "HDFC")).Id;
        var custId = (await db.Ledgers.FirstAsync(l => l.Code == "CUST1")).Id;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // BRS: post two bank transactions and mark only the first cleared
        await posting.PostLedgerEntriesAsync(1, 1, today, "Voucher", 1, "REC-1", "Cheque Deposit",
            [(bankId, null, 5000m, 0m), (custId, null, 0m, 5000m)]);
        await posting.PostLedgerEntriesAsync(1, 1, today, "Voucher", 2, "PAY-1", "Supplier Cheque",
            [(custId, null, 1200m, 0m), (bankId, null, 0m, 1200m)]);

        var brsBefore = await reports.GetBankReconciliationAsync(bankId, 1, today);
        Assert.Equal(3800m, brsBefore.BookBalance);
        Assert.Equal(0m, brsBefore.ClearedBalance);
        Assert.Equal(5000m, brsBefore.DepositsInTransitTotal);
        Assert.Equal(1200m, brsBefore.UnclearedPaymentsTotal);

        var depositId = brsBefore.Entries.First(e => e.DebitAmount == 5000m).LedgerEntryId;
        var marked = await reports.MarkBankReconciledAsync(new MarkBankReconciledRequest([
            new MarkBankReconciledItem(depositId, today, "STMT-REF-001")
        ]));
        Assert.Equal(1, marked);

        var brsAfter = await reports.GetBankReconciliationAsync(bankId, 1, today);
        Assert.Equal(5000m, brsAfter.ClearedBalance);
        Assert.Equal(0m, brsAfter.DepositsInTransitTotal);
        Assert.Equal(1200m, brsAfter.UnclearedPaymentsTotal);

        // Item Profit & Dashboard KPIs
        var item = await db.Items.FirstAsync(i => i.Id == 1);
        item.ReorderLevel = 20m;
        db.ItemStockBalances.Add(new ItemStockBalance
        {
            BranchId = 1, GodownId = 1, ItemId = 1, BatchNo = "B-PROFIT",
            AvailableQuantity = 5m, AverageCost = 200m, ExpiryDate = today.AddDays(10)
        });
        var sup = new Supplier { BranchId = 1, LedgerId = custId, Code = "SUP1", Name = "Test Supplier", Gstin = "32AAACS1234F1Z5", StateCode = "32", IsActive = true };
        var cust = new Customer { BranchId = 1, LedgerId = custId, Code = "CUS1", Name = "Walk-in Buyer", StateCode = "32", IsActive = true };
        db.Suppliers.Add(sup);
        db.Customers.Add(cust);
        await db.SaveChangesAsync();

        db.SalesInvoices.Add(new SalesInvoice
        {
            BranchId = 1, DocumentTypeId = 1, FinancialYearId = 1, CustomerId = cust.Id, GodownId = 1,
            InvoiceNumber = "INV-1", InvoiceDate = today, TaxableTotal = 1000m, GrandTotal = 1180m,
            Lines = [new SalesInvoiceLine { ItemId = 1, GodownId = 1, Quantity = 2m, UnitPrice = 500m, TaxableValue = 1000m, LineTotal = 1180m }]
        });
        db.PurchaseInvoices.Add(new PurchaseInvoice
        {
            BranchId = 1, DocumentTypeId = 2, FinancialYearId = 1, SupplierId = sup.Id, GodownId = 1,
            BillNumber = "PUR-1", SupplierInvoiceNo = "SUP-901", BillDate = today, TaxableTotal = 2000m, CgstTotal = 180m, SgstTotal = 180m, GrandTotal = 2360m
        });
        await db.SaveChangesAsync();

        var profit = await reports.GetItemProfitReportAsync(1, today.AddDays(-1), today);
        Assert.Single(profit.Rows);
        Assert.Equal(1000m, profit.TotalNetSales);
        Assert.Equal(400m, profit.TotalCost);
        Assert.Equal(600m, profit.TotalGrossProfit);
        Assert.Equal(60m, profit.OverallMarginPercent);

        var dash = await reports.GetDashboardSummaryAsync(1, expiryLookaheadDays: 30);
        Assert.Equal(1, dash.TodaySalesCount);
        Assert.Equal(1180m, dash.TodaySalesTotal);
        Assert.Equal(1, dash.LowStockItemsCount);
        Assert.Equal(1, dash.ExpiringBatchesCount);

        // GSTR-2B Match
        var gstSvc = new GstComplianceService(
            db,
            Microsoft.Extensions.Options.Options.Create(new Ofa.Infrastructure.Tenancy.TenancyOptions { MasterKey = "TEST_KEY_32_CHARS_LONG_FOR_AES256" }),
            clock);
        var match = await gstSvc.MatchGstr2bAsync(new Gstr2bMatchRequest(
            1, today.AddDays(-1), today,
            [
                new Gstr2bEntryInput("32AAACS1234F1Z5", "Test Supplier", "SUP-901", today, 2000m, 0m, 180m, 180m, 0m),
                new Gstr2bEntryInput("32AAACX9999K1Z1", "Portal Only Co", "PORTAL-55", today, 500m, 90m, 0m, 0m, 0m)
            ]));
        Assert.Equal(1, match.MatchedCount);
        Assert.Equal(1, match.MissingInBooksCount);
        Assert.Equal(360m, match.MatchedItcAmount);
        Assert.Equal(90m, match.AtRiskItcAmount);
    }
}
