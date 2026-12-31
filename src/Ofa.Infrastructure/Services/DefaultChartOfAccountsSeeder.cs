using Microsoft.EntityFrameworkCore;
using Ofa.Domain.Entities.Tenant;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Services;

/// <summary>
/// Seeds an industry-standard 5-Nature (Assets, Liabilities, Equity, Income, Expense)
/// hierarchical Chart of Accounts supporting Trading Gross Profit, Indirect P&amp;L,
/// Balance Sheet trees, Schedule-III codes, and Cash Flow classification.
/// </summary>
public static class DefaultChartOfAccountsSeeder
{
    public static async Task SeedAsync(TenantDbContext db, CancellationToken ct = default)
    {
        if (await db.LedgerGroups.AnyAsync(ct)) return;

        // 1. Top-level Primary Groups
        var grpEquity = NewPrimary("EQUITY", "Capital & Equity", AccountNature.Equity, CashFlowCategory.Financing, "BS-EQ", 10);
        var grpLoans = NewPrimary("LOANS", "Loans & Borrowings", AccountNature.Liabilities, CashFlowCategory.Financing, "BS-NCL", 20);
        var grpCurLiab = NewPrimary("CUR_LIAB", "Current Liabilities", AccountNature.Liabilities, CashFlowCategory.Operating, "BS-CL", 30);
        var grpFixedAssets = NewPrimary("FIXED_ASSETS", "Fixed Assets", AccountNature.Assets, CashFlowCategory.Investing, "BS-FA", 40);
        var grpInvestments = NewPrimary("INVESTMENTS", "Investments", AccountNature.Assets, CashFlowCategory.Investing, "BS-INV", 50);
        var grpCurAssets = NewPrimary("CUR_ASSETS", "Current Assets", AccountNature.Assets, CashFlowCategory.Operating, "BS-CA", 60);

        var grpSales = NewPrimary("SALES_GRP", "Sales Accounts", AccountNature.Income, CashFlowCategory.Operating, "PL-REV", 70, affectsGross: true);
        var grpDirectInc = NewPrimary("DIR_INC", "Direct Incomes", AccountNature.Income, CashFlowCategory.Operating, "PL-DI", 80, affectsGross: true);
        var grpPurchase = NewPrimary("PURCHASE_GRP", "Purchase Accounts", AccountNature.Expense, CashFlowCategory.Operating, "PL-COGS", 90, affectsGross: true);
        var grpDirectExp = NewPrimary("DIR_EXP", "Direct Expenses", AccountNature.Expense, CashFlowCategory.Operating, "PL-DE", 100, affectsGross: true);
        var grpIndirectInc = NewPrimary("IND_INC", "Indirect Incomes", AccountNature.Income, CashFlowCategory.Operating, "PL-II", 110, affectsGross: false);
        var grpIndirectExp = NewPrimary("IND_EXP", "Indirect Expenses", AccountNature.Expense, CashFlowCategory.Operating, "PL-IE", 120, affectsGross: false);

        var primaries = new[]
        {
            grpEquity, grpLoans, grpCurLiab, grpFixedAssets, grpInvestments, grpCurAssets,
            grpSales, grpDirectInc, grpPurchase, grpDirectExp, grpIndirectInc, grpIndirectExp
        };
        db.LedgerGroups.AddRange(primaries);
        await db.SaveChangesAsync(ct);

        foreach (var p in primaries)
        {
            p.HierarchyPath = $"/{p.Id}/";
            p.Depth = 0;
        }

        // 2. Standard Nested Sub-Groups (Depth 1)
        var subGroups = new[]
        {
            NewChild("RESERVES", "Reserves & Surplus", grpEquity, "BS-EQ-RES", 11),
            NewChild("BANK_OD", "Bank OD / Cash Credit", grpLoans, "BS-CL-OD", 21),
            NewChild("CREDITORS", "Sundry Creditors", grpCurLiab, "BS-CL-TP", 31),
            NewChild("DUTIES", "Duties & Taxes", grpCurLiab, "BS-CL-TAX", 32),
            NewChild("PROVISIONS", "Provisions", grpCurLiab, "BS-CL-PROV", 33),
            NewChild("DEBTORS", "Sundry Debtors", grpCurAssets, "BS-CA-TR", 61),
            NewChild("CASH_GRP", "Cash-in-Hand", grpCurAssets, "BS-CA-CASH", 62, CashFlowCategory.CashAndCashEquivalents),
            NewChild("BANK_GRP", "Bank Accounts", grpCurAssets, "BS-CA-BANK", 63, CashFlowCategory.CashAndCashEquivalents),
            NewChild("ADVANCES", "Deposits & Advances", grpCurAssets, "BS-CA-ADV", 64)
        };
        db.LedgerGroups.AddRange(subGroups);
        await db.SaveChangesAsync(ct);

        foreach (var c in subGroups)
        {
            c.HierarchyPath = $"/{c.ParentGroupId}/{c.Id}/";
            c.Depth = 1;
        }

        // 3. Standard System Ledgers
        var cashGrp = subGroups.First(g => g.Code == "CASH_GRP");
        var dutiesGrp = subGroups.First(g => g.Code == "DUTIES");

        db.Ledgers.AddRange(
            new Ledger { LedgerGroupId = cashGrp.Id, Code = "CASH", Name = "Cash Account", IsSystemLedger = true },
            new Ledger { LedgerGroupId = grpEquity.Id, Code = "CAPITAL", Name = "Owner / Share Capital", IsSystemLedger = true },
            new Ledger { LedgerGroupId = grpSales.Id, Code = "SALES", Name = "Sales Account", IsSystemLedger = true },
            new Ledger { LedgerGroupId = grpPurchase.Id, Code = "PURCHASE", Name = "Purchase Account", IsSystemLedger = true },
            new Ledger { LedgerGroupId = dutiesGrp.Id, Code = "CGST", Name = "CGST Ledger", IsSystemLedger = true },
            new Ledger { LedgerGroupId = dutiesGrp.Id, Code = "SGST", Name = "SGST Ledger", IsSystemLedger = true },
            new Ledger { LedgerGroupId = dutiesGrp.Id, Code = "IGST", Name = "IGST Ledger", IsSystemLedger = true },
            new Ledger { LedgerGroupId = dutiesGrp.Id, Code = "CESS", Name = "Cess Payable", IsSystemLedger = true },
            new Ledger { LedgerGroupId = dutiesGrp.Id, Code = "CIGCESS", Name = "Cigarette Cess Payable", IsSystemLedger = true },
            // Placed under Indirect Expenses so Gross Profit / COGS stays 100% pure
            new Ledger { LedgerGroupId = grpIndirectExp.Id, Code = "ROUNDOFF", Name = "Round Off", IsSystemLedger = true }
        );

        await db.SaveChangesAsync(ct);
    }

    private static LedgerGroup NewPrimary(string code, string name, AccountNature nature, CashFlowCategory cf, string sched, int order, bool affectsGross = false) =>
        new()
        {
            Code = code,
            Name = name,
            Nature = nature,
            AffectsGrossProfit = affectsGross,
            CashFlowCategory = cf,
            ScheduleCode = sched,
            SortOrder = order,
            IsSystemGroup = true,
            IsActive = true
        };

    private static LedgerGroup NewChild(string code, string name, LedgerGroup parent, string sched, int order, CashFlowCategory? cfOverride = null) =>
        new()
        {
            Code = code,
            Name = name,
            ParentGroupId = parent.Id,
            Nature = parent.Nature,
            AffectsGrossProfit = parent.AffectsGrossProfit,
            CashFlowCategory = cfOverride ?? parent.CashFlowCategory,
            ScheduleCode = sched,
            SortOrder = order,
            IsSystemGroup = true,
            IsActive = true
        };
}
