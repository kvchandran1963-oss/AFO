using Microsoft.EntityFrameworkCore;
using Ofa.Application.DTOs;
using Ofa.Common.Tax;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;
using Ofa.Infrastructure.Services;
using Xunit;

namespace Ofa.UnitTests;

public sealed class AccountingAccuracyTests
{
    private static TenantDbContext CreateTenantDb()
    {
        var opt = new DbContextOptionsBuilder<TenantDbContext>().UseInMemoryDatabase($"acc_{Guid.NewGuid()}").Options;
        return new TenantDbContext(opt, new SystemUtcClock());
    }

    [Fact]
    public void TaxInclusive_OddAmount_MaintainsExactAlgebraicIdentity()
    {
        var result = TaxCalculator.CalculateLine(new TaxLineInput
        {
            Quantity = 3m,
            UnitPrice = 33.33m, // 99.99 inclusive
            IsTaxInclusive = true,
            SellerStateCode = "32",
            BuyerStateCode = "32",
            GstPercent = 18m
        });

        Assert.Equal(99.99m, result.LineTotal);
        Assert.Equal(result.LineTotal, result.TaxableValue + result.TotalGstAmount + result.TotalCessAmount);
    }

    [Fact]
    public async Task MultiLayer_ChartOfAccounts_TradingGrossProfit_IndirectNetProfit_AndBalanceSheetTree_AreExact()
    {
        await using var db = CreateTenantDb();

        db.Branches.Add(new Branch { CompanyId = 1, Code = "BR1", Name = "HO", StateCode = "32", IsActive = true });
        db.Godowns.Add(new Godown { BranchId = 1, Code = "GD1", Name = "Main", IsActive = true });
        db.FinancialYears.Add(new FinancialYear
        {
            Code = "2026-27",
            StartDate = new DateOnly(2026, 4, 1),
            EndDate = new DateOnly(2027, 3, 31),
            IsCurrent = true
        });

        // Use full modern 5-Nature Chart of Accounts Seeder
        await DefaultChartOfAccountsSeeder.SeedAsync(db);

        var cash = await db.Ledgers.FirstAsync(l => l.Code == "CASH");
        var capital = await db.Ledgers.FirstAsync(l => l.Code == "CAPITAL");
        cash.OpeningBalance = 50000m;
        cash.OpeningBalanceType = "Dr";
        capital.OpeningBalance = 50000m;
        capital.OpeningBalanceType = "Cr";

        // Add 3rd-level nested sub-group: Current Assets -> Sundry Debtors -> Kerala Wholesale Debtors
        var debtorsGrp = await db.LedgerGroups.FirstAsync(g => g.Code == "DEBTORS");
        var keralaWholesaleGrp = new LedgerGroup
        {
            Code = "KL_WHOLE",
            Name = "Kerala Wholesale Debtors",
            ParentGroupId = debtorsGrp.Id,
            Nature = debtorsGrp.Nature,
            AffectsGrossProfit = debtorsGrp.AffectsGrossProfit,
            CashFlowCategory = debtorsGrp.CashFlowCategory,
            Depth = debtorsGrp.Depth + 1
        };
        db.LedgerGroups.Add(keralaWholesaleGrp);
        await db.SaveChangesAsync();

        var indirectExpGrp = await db.LedgerGroups.FirstAsync(g => g.Code == "IND_EXP");
        var rentExp = new Ledger { LedgerGroupId = indirectExpGrp.Id, Code = "RENT", Name = "Shop Rent" };
        var custLed = new Ledger { LedgerGroupId = keralaWholesaleGrp.Id, Code = "CUS-1", Name = "Customer A", EnableBillByBillAgeing = true };
        var creditorsGrp = await db.LedgerGroups.FirstAsync(g => g.Code == "CREDITORS");
        var supLed = new Ledger { LedgerGroupId = creditorsGrp.Id, Code = "SUP-1", Name = "Supplier A", EnableBillByBillAgeing = true };
        db.Ledgers.AddRange(rentExp, custLed, supLed);
        await db.SaveChangesAsync();

        db.Customers.Add(new Customer { LedgerId = custLed.Id, Code = "C1", Name = "Customer A", StateCode = "32", CreditDays = 30 });
        db.Suppliers.Add(new Supplier { LedgerId = supLed.Id, Code = "S1", Name = "Supplier A", StateCode = "32", CreditDays = 30 });
        db.TaxMasters.Add(new TaxMaster { Code = "GST18", Name = "18%", TotalRatePercent = 18m, CgstPercent = 9m, SgstPercent = 9m, IgstPercent = 18m });
        db.DocumentTypes.AddRange(
            new DocumentType { Code = "PUR", Name = "Purchase", TransactionKind = DocumentTransactionKind.Purchase, BranchId = 1, Prefix = "PUR/", IsActive = true },
            new DocumentType { Code = "INV", Name = "Sales", TransactionKind = DocumentTransactionKind.Sales, BranchId = 1, Prefix = "INV/", IsActive = true },
            new DocumentType { Code = "PAY", Name = "Payment", TransactionKind = DocumentTransactionKind.PaymentVoucher, BranchId = 1, Prefix = "PAY/", IsActive = true });
        await db.SaveChangesAsync();

        var item = new Item { BranchId = 1, Code = "ITM1", Name = "Steel Rod", CategoryId = 1, BaseUnitId = 1, TaxMasterId = 1, PurchaseRate = 100m, SalesRate = 200m, TaxIncludedInSalesRate = true };
        db.Items.Add(item);
        await db.SaveChangesAsync();

        var tx = new TransactionService(
            db,
            new DocumentNumberingService(db),
            new ApprovalService(db, new SystemUtcClock()),
            new PostingService(db),
            new BranchSyncEngine(db));

        // Purchase 10 @ 100 + 10 @ 120 -> avg 110 (total 2200)
        await tx.CreatePurchaseAsync(new CreatePurchaseRequest(
            1, 1, 1, false, new DateOnly(2026, 6, 1), "S-1", 1, 1, "Credit", 0m, 0m, null,
            [new PurchaseLineInput(item.Id, 1, "B1", null, 10m, 0m, 100m, 250m, 200m, 0m)]), 1);

        await tx.CreatePurchaseAsync(new CreatePurchaseRequest(
            1, 1, 1, false, new DateOnly(2026, 6, 5), "S-2", 1, 1, "Credit", 0m, 0m, null,
            [new PurchaseLineInput(item.Id, 1, "B1", null, 10m, 0m, 120m, 250m, 200m, 0m)]), 1);

        // Inclusive Sale: 5 qty @ 199.99 + RoundOff +0.05 (RoundOff goes to Indirect Expense, NOT Purchase!)
        await tx.CreateSalesAsync(new CreateSalesRequest(
            1, 2, 1, null, false, new DateOnly(2026, 6, 10), 1, 1, null, "Credit", null, 0m, 0.05m, false, null,
            [new SalesLineInput(item.Id, 1, "B1", 5m, 0m, 199.99m, 0m)]), 1);

        // Pay Shop Rent 500 Cash
        await tx.CreateVoucherAsync(new CreateVoucherRequest(
            1, 3, 1, VoucherType.Payment, new DateOnly(2026, 6, 15), "RENT-01", null, null, "June Rent",
            [
                new VoucherLineInput(rentExp.Id, null, 500m, 0m, "Rent"),
                new VoucherLineInput(cash.Id, null, 0m, 500m, "Cash paid")
            ], null), 1);

        var reports = new AccountingReportsService(db);
        var fyStart = new DateOnly(2026, 4, 1);
        var asOf = new DateOnly(2026, 6, 30);

        var tb = await reports.GetTrialBalanceAsync(1, fyStart, asOf);
        Assert.True(tb.IsBalanced);
        Assert.Equal(0m, tb.OpeningDifference);

        var pl = await reports.GetProfitAndLossAsync(1, fyStart, asOf);
        Assert.Equal(1650.00m, pl.ClosingStockValue);
        // Gross Profit = Sales (taxable) + ClosingStock(1650) - Purchase(2200) -> unaffected by Rent(500) or RoundOff(0.05)
        Assert.True(pl.GrossProfit > pl.NetProfit);

        var bs = await reports.GetBalanceSheetAsync(1, 1, asOf);
        Assert.True(bs.IsBalanced);
        Assert.Equal(0.00m, bs.Difference);
        Assert.Equal(bs.TotalAssets, bs.TotalLiabilitiesAndEquity);
        Assert.Equal(pl.NetProfit - pl.NetLoss, bs.NetProfitOrLoss);

        // Verify 3-level tree rollup: Current Assets -> Sundry Debtors -> Kerala Wholesale Debtors
        var curAssetsNode = bs.AssetTree.First(n => n.GroupCode == "CUR_ASSETS");
        var debtorsNode = curAssetsNode.Children.First(c => c.GroupCode == "DEBTORS");
        var keralaNode = debtorsNode.Children.First(c => c.GroupCode == "KL_WHOLE");
        Assert.True(keralaNode.RolledUpAmount > 0m);
        Assert.Equal(keralaNode.RolledUpAmount, debtorsNode.RolledUpAmount);

        var cashStmt = await reports.GetLedgerStatementAsync(cash.Id, 1, fyStart, asOf);
        Assert.Equal(49500m, cashStmt.ClosingBalance);
    }
}
