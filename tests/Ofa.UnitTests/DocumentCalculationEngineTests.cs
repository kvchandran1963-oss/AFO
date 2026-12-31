using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Tax;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Master;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure;
using Ofa.Infrastructure.Persistence;
using Ofa.Infrastructure.Services;
using Xunit;

namespace Ofa.UnitTests;

public sealed class DocumentCalculationEngineTests
{
    [Fact]
    public void Engine_Applies_CompositionDealer_BillDiscountExclusion_SqFt_And_AutoRoundOff()
    {
        // Case 1: Composition dealer -> GST & Cess must be zeroed even if item carries 18% GST
        var compResult = DocumentCalculationEngine.Calculate(new DocumentCalculationRequest
        {
            DocumentKind = CalculationDocumentKind.Sales,
            SellerStateCode = "32",
            BuyerStateCode = "32",
            GlobalDiscountPercent = 10m,
            BillDiscountPercent = 5m, // Must be skipped due to Global Line Discount mutual exclusion
            Settings = new CalculationSettingsSnapshot
            {
                IsCompositionDealer = true,
                SqftCalculationEnabled = true,
                GlobalDiscountEnabled = true,
                BillDiscountEnabled = true,
                CigaretteCessEnabled = true,
                RoundOffEnabled = true,
                AdjustmentEnabled = true
            },
            AdjustmentAmount = 0.25m,
            Lines =
            [
                new DocumentLineCalculationInput
                {
                    ItemId = 1,
                    Length = 4m,
                    Width = 2.5m, // SqFt = 10
                    PieceCount = 1m,
                    UnitPrice = 100.30m,
                    GstPercent = 18m,
                    CigaretteCessPerUnit = 5m
                }
            ]
        });

        Assert.Equal(10m, compResult.Lines[0].EffectiveQuantity);
        Assert.Equal(1003.00m, compResult.GrossTotal);
        Assert.Equal(100.30m, compResult.DiscountTotal); // Only 10% global discount applied, 5% bill discount excluded
        Assert.Equal(0m, compResult.BillDiscountTotal);
        Assert.Equal(0m, compResult.CgstTotal);
        Assert.Equal(0m, compResult.SgstTotal);
        Assert.Equal(0m, compResult.CigaretteCessTotal);
        // Raw = 902.70 + 0.25 adj = 902.95 -> rounds to 903.00 (+0.05)
        Assert.Equal(0.05m, compResult.RoundOff);
        Assert.Equal(903.00m, compResult.GrandTotal);
    }

    [Fact]
    public void Engine_Applies_Purchase_LandingCost_FreeQty_And_AutoRate_CostVsMrp()
    {
        // COST-based markup: 10 paid + 2 free = 12 units received; Taxable = 1000, Freight = 200 -> Landing = 1200 / 12 = 100/unit; +25% = 125
        var costBased = DocumentCalculationEngine.Calculate(new DocumentCalculationRequest
        {
            DocumentKind = CalculationDocumentKind.Purchase,
            OtherCharges = 200m,
            Settings = new CalculationSettingsSnapshot
            {
                FreeQuantityEnabled = true,
                LandingCostAutoUpdate = true,
                AutoRateCalculation = true,
                AutoRateAgainst = "COST",
                RoundOffEnabled = false
            },
            Lines =
            [
                new DocumentLineCalculationInput
                {
                    ItemId = 1,
                    Quantity = 10m,
                    FreeQuantity = 2m,
                    UnitPrice = 100m,
                    Mrp = 200m,
                    MarginPercent = 25m,
                    GstPercent = 18m
                }
            ]
        });

        Assert.Equal(2m, costBased.Lines[0].EffectiveFreeQuantity);
        Assert.Equal(200m, costBased.Lines[0].AllocatedFreightAmount);
        Assert.Equal(100m, costBased.Lines[0].LandingCostPerUnit);
        Assert.Equal(125m, costBased.Lines[0].SuggestedSalesRate);

        // MRP-based margin: MRP 200 - 15% = 170
        var mrpBased = DocumentCalculationEngine.Calculate(new DocumentCalculationRequest
        {
            DocumentKind = CalculationDocumentKind.Purchase,
            Settings = new CalculationSettingsSnapshot
            {
                AutoRateCalculation = true,
                AutoRateAgainst = "MRP"
            },
            Lines =
            [
                new DocumentLineCalculationInput
                {
                    ItemId = 1,
                    Quantity = 5m,
                    UnitPrice = 100m,
                    Mrp = 200m,
                    MarginPercent = 15m,
                    GstPercent = 18m
                }
            ]
        });

        Assert.Equal(170m, mrpBased.Lines[0].SuggestedSalesRate);
    }

    [Fact]
    public async Task TransactionService_Uses_TenantSettings_For_MinRate_NegativeStock_CigCess_And_RoundOff()
    {
        var clock = new SystemUtcClock();
        var mOpt = new DbContextOptionsBuilder<MasterDbContext>().UseInMemoryDatabase($"m_calc_{Guid.NewGuid()}").Options;
        var tOpt = new DbContextOptionsBuilder<TenantDbContext>().UseInMemoryDatabase($"t_calc_{Guid.NewGuid()}").Options;

        await using var master = new MasterDbContext(mOpt, clock);
        await using var db = new TenantDbContext(tOpt, clock);

        master.Tenants.Add(new Tenant { TenantKey = "calc-demo", CompanyName = "Calc Demo", Status = TenantStatus.Active });
        await master.SaveChangesAsync();

        db.Branches.Add(new Branch { CompanyId = 1, Code = "BR1", Name = "HO", StateCode = "32", IsActive = true });
        db.Godowns.Add(new Godown { BranchId = 1, Code = "GD1", Name = "Main", IsActive = true });
        db.FinancialYears.Add(new FinancialYear { Code = "2026-27", StartDate = new DateOnly(2026, 4, 1), EndDate = new DateOnly(2027, 3, 31), IsCurrent = true });
        db.LedgerGroups.AddRange(
            new LedgerGroup { Code = "ASSETS", Name = "Assets", Nature = AccountNature.Assets },
            new LedgerGroup { Code = "DUTIES", Name = "Duties", Nature = AccountNature.Liabilities },
            new LedgerGroup { Code = "SALES_GRP", Name = "Sales", Nature = AccountNature.Income, AffectsGrossProfit = true },
            new LedgerGroup { Code = "IND_EXP", Name = "Indirect Expense", Nature = AccountNature.Expense });
        await db.SaveChangesAsync();

        db.Ledgers.AddRange(
            new Ledger { LedgerGroupId = 1, Code = "CASH", Name = "Cash" },
            new Ledger { LedgerGroupId = 1, Code = "CUS1", Name = "Buyer" },
            new Ledger { LedgerGroupId = 3, Code = "SALES", Name = "Sales" },
            new Ledger { LedgerGroupId = 2, Code = "CGST", Name = "CGST" },
            new Ledger { LedgerGroupId = 2, Code = "SGST", Name = "SGST" },
            new Ledger { LedgerGroupId = 2, Code = "IGST", Name = "IGST" },
            new Ledger { LedgerGroupId = 2, Code = "CESS", Name = "CESS" },
            new Ledger { LedgerGroupId = 2, Code = "CIGCESS", Name = "CIGCESS" },
            new Ledger { LedgerGroupId = 4, Code = "ROUNDOFF", Name = "Round Off" });
        db.Customers.Add(new Customer { LedgerId = 2, Code = "C1", Name = "Buyer", StateCode = "32" });
        db.TaxMasters.Add(new TaxMaster { Code = "GST18", Name = "18%", TotalRatePercent = 18m, CgstPercent = 9m, SgstPercent = 9m, IgstPercent = 18m });
        db.DocumentTypes.Add(new DocumentType { Code = "INV", Name = "Sales", TransactionKind = DocumentTransactionKind.Sales, BranchId = 1, Prefix = "INV/", IsActive = true });

        var item = new Item
        {
            BranchId = 1, Code = "CIG1", Name = "Premium Pack", CategoryId = 1, BaseUnitId = 1, TaxMasterId = 1,
            PurchaseRate = 50m, SalesRate = 100.20m, MinimumRate = 90m, CigaretteCessPercent = 5m, CigaretteCessPerUnit = 2m
        };
        db.Items.Add(item);
        db.ItemStockBalances.Add(new ItemStockBalance { BranchId = 1, GodownId = 1, ItemId = 1, AvailableQuantity = 5m, AverageCost = 50m });

        // Enable CigCess, BillDiscount, MinRate enforcement, Auto RoundOff, and disallow Negative Stock
        db.SettingEntries.AddRange(
            new SettingEntry { Key = "tax.cigaretteCessEnabled", Scope = SettingScope.Company, ValueJson = "true" },
            new SettingEntry { Key = "sales.billDiscountEnabled", Scope = SettingScope.Company, ValueJson = "true" },
            new SettingEntry { Key = "inventory.itemMinRateEnforced", Scope = SettingScope.Company, ValueJson = "true" },
            new SettingEntry { Key = "sales.negativeStockAllowed", Scope = SettingScope.Company, ValueJson = "false" },
            new SettingEntry { Key = "sales.roundOffEnabled", Scope = SettingScope.Company, ValueJson = "true" });
        await db.SaveChangesAsync();

        var ctx = new TenantResolutionState { TenantKey = "calc-demo", UserId = 1, BranchId = 1 };
        var settingsSvc = new SettingsService(db, master, ctx);
        var tx = new TransactionService(db, new DocumentNumberingService(db), new ApprovalService(db, clock), new PostingService(db), new BranchSyncEngine(db), settingsService: settingsSvc);

        // 1. Min-Rate guard blocks selling below 90
        await Assert.ThrowsAsync<InvalidOperationException>(() => tx.CreateSalesAsync(new CreateSalesRequest(
            1, 1, 1, null, false, new DateOnly(2026, 12, 28), 1, 1, null, "Cash", null, 0m, 0m, false, null,
            [new SalesLineInput(item.Id, 1, null, 2m, 0m, 80m, 0m)]), 1));

        // 2. Negative-Stock guard blocks selling 8 units when only 5 exist
        await Assert.ThrowsAsync<InvalidOperationException>(() => tx.CreateSalesAsync(new CreateSalesRequest(
            1, 1, 1, null, false, new DateOnly(2026, 12, 28), 1, 1, null, "Cash", null, 0m, 0m, false, null,
            [new SalesLineInput(item.Id, 1, null, 8m, 0m, 100.20m, 0m)]), 1));

        // 3. Valid sale (2 units @ 100.20 with 10% bill discount + 18% GST + 5% + ₹2/unit CigCess + Auto RoundOff)
        var sale = await tx.CreateSalesAsync(new CreateSalesRequest(
            1, 1, 1, null, false, new DateOnly(2026, 12, 28), 1, 1, null, "Cash", null, 0m, 0m, false, "Calculated via engine",
            [new SalesLineInput(item.Id, 1, null, 2m, 0m, 100.20m, 0m)],
            BillDiscountPercent: 10m), 1);

        Assert.True(sale.CigaretteCessTotal > 0m);
        Assert.Equal(Math.Round(sale.GrandTotal, 0, MidpointRounding.AwayFromZero), sale.GrandTotal);
        Assert.True(sale.IsPosted);
    }
}
