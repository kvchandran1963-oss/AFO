using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Models;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;
using Ofa.Infrastructure.Services;
using Xunit;

namespace Ofa.UnitTests;

public sealed class TransactionSerializationAndFlowTests
{
    private static readonly JsonSerializerOptions StrictCycleOptions = new(JsonSerializerDefaults.Web);
    private static readonly JsonSerializerOptions ApiJsonOptions = new(JsonSerializerDefaults.Web)
    {
        ReferenceHandler = ReferenceHandler.IgnoreCycles
    };

    [Fact]
    public async Task AllTransactions_SaveCleanly_AndSerializeWithoutReferenceCycleErrors()
    {
        var clock = new SystemUtcClock();
        var tOpt = new DbContextOptionsBuilder<TenantDbContext>().UseInMemoryDatabase($"tx_ser_{Guid.NewGuid()}").Options;
        await using var db = new TenantDbContext(tOpt, clock);

        db.Companies.Add(new Company { Code = "TST", Name = "Test ERP", StateCode = "32", CurrencyCode = "INR", CurrencySymbol = "₹" });
        db.Branches.AddRange(
            new Branch { CompanyId = 1, Code = "BR-01", Name = "Head Office", StateCode = "32", IsHeadOffice = true, IsActive = true },
            new Branch { CompanyId = 1, Code = "BR-02", Name = "Branch Two", StateCode = "32", IsActive = true });
        db.Godowns.AddRange(
            new Godown { BranchId = 1, Code = "GD-01", Name = "Main Store", IsDefault = true, IsActive = true },
            new Godown { BranchId = 2, Code = "GD-02", Name = "Branch Two Store", IsDefault = true, IsActive = true });
        db.FinancialYears.Add(new FinancialYear
        {
            Code = "2026-27", StartDate = new DateOnly(2026, 4, 1), EndDate = new DateOnly(2027, 3, 31), IsCurrent = true
        });
        await db.SaveChangesAsync();

        await DefaultChartOfAccountsSeeder.SeedAsync(db);
        var debtorsGrp = await db.LedgerGroups.FirstAsync(g => g.Code == "DEBTORS");
        var creditorsGrp = await db.LedgerGroups.FirstAsync(g => g.Code == "CREDITORS");
        var cashLed = await db.Ledgers.FirstAsync(l => l.Code == "CASH");

        var custLed = new Ledger { LedgerGroupId = debtorsGrp.Id, BranchId = 1, Code = "CUS-0360", Name = "Alankar Apparels", EnableBillByBillAgeing = true };
        var supLed = new Ledger { LedgerGroupId = creditorsGrp.Id, BranchId = 1, Code = "SUP-0001", Name = "Raymond Mills", EnableBillByBillAgeing = true };
        db.Ledgers.AddRange(custLed, supLed);
        await db.SaveChangesAsync();

        var cust = new Customer { LedgerId = custLed.Id, BranchId = 1, Code = "C0360", Name = "Alankar Apparels", StateCode = "32", CreditDays = 30 };
        var sup = new Supplier { LedgerId = supLed.Id, BranchId = 1, Code = "S0001", Name = "Raymond Mills", StateCode = "32", CreditDays = 30 };
        db.Customers.Add(cust);
        db.Suppliers.Add(sup);

        db.TaxMasters.Add(new TaxMaster { Code = "GST-5", Name = "GST 5%", TotalRatePercent = 5m, CgstPercent = 2.5m, SgstPercent = 2.5m, IgstPercent = 5m });
        db.ItemCategories.Add(new ItemCategory { Code = "GEN", Name = "General" });
        db.UnitsOfMeasure.Add(new UnitOfMeasure { Code = "NOS", Name = "Numbers" });
        db.DocumentTypes.AddRange(
            new DocumentType { Code = "INV", Name = "Tax Invoice", TransactionKind = DocumentTransactionKind.Sales, BranchId = 1, Prefix = "INV", Separator = "/", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "QTN", Name = "Sales Quotation", TransactionKind = DocumentTransactionKind.SalesQuotation, BranchId = 1, Prefix = "QTN", Separator = "/", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "ORD", Name = "Sales Order", TransactionKind = DocumentTransactionKind.SalesOrder, BranchId = 1, Prefix = "ORD", Separator = "/", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "PUR", Name = "Purchase Bill", TransactionKind = DocumentTransactionKind.Purchase, BranchId = 1, Prefix = "PUR", Separator = "/", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "REC", Name = "Receipt Voucher", TransactionKind = DocumentTransactionKind.ReceiptVoucher, BranchId = 1, Prefix = "REC", Separator = "-", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "TRF", Name = "Stock Transfer", TransactionKind = DocumentTransactionKind.StockTransfer, BranchId = 1, Prefix = "TRF", Separator = "/", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true });
        await db.SaveChangesAsync();

        var item = new Item
        {
            BranchId = 1, Code = "D6924", Name = "FEEDING KURTI 6211", CategoryId = 1, BaseUnitId = 1, TaxMasterId = 1,
            PurchaseRate = 735m, MinimumRate = 735m, SalesRate = 1170m, Mrp = 1299m
        };
        db.Items.Add(item);
        await db.SaveChangesAsync();

        var numbering = new DocumentNumberingService(db);
        var approval = new ApprovalService(db, clock);
        var posting = new PostingService(db);
        var batchStock = new BatchStockService(db, clock);
        var branchSync = new BranchSyncEngine(db);
        var txSvc = new TransactionService(db, numbering, approval, posting, branchSync, batchStock);
        var opsSvc = new OperationsService(db, txSvc, numbering, posting, clock, batchStock);
        var extrasSvc = new CommercialAndProductionExtrasService(db, numbering, txSvc, batchStock, clock);

        var today = new DateOnly(2026, 12, 28);
        var purDocId = (await db.DocumentTypes.FirstAsync(d => d.TransactionKind == DocumentTransactionKind.Purchase)).Id;
        var ordDocId = (await db.DocumentTypes.FirstAsync(d => d.TransactionKind == DocumentTransactionKind.SalesOrder)).Id;
        var qtnDocId = (await db.DocumentTypes.FirstAsync(d => d.TransactionKind == DocumentTransactionKind.SalesQuotation)).Id;
        var invDocId = (await db.DocumentTypes.FirstAsync(d => d.TransactionKind == DocumentTransactionKind.Sales)).Id;
        var recDocId = (await db.DocumentTypes.FirstAsync(d => d.TransactionKind == DocumentTransactionKind.ReceiptVoucher)).Id;
        var trfDocId = (await db.DocumentTypes.FirstAsync(d => d.TransactionKind == DocumentTransactionKind.StockTransfer)).Id;

        // 1. Purchase
        var purchase = await txSvc.CreatePurchaseAsync(new CreatePurchaseRequest(
            1, purDocId, 1, false, today, "SUP-100", sup.Id, 1, "Credit", 0m, 0m, "Purchase",
            [new PurchaseLineInput(item.Id, 1, null, null, 5m, 0m, 735m, 1299m, 1170m, 0m)]), userId: 1);
        Assert.True(purchase.IsPosted);
        Assert.Throws<JsonException>(() => { JsonSerializer.Serialize(ApiResponse<PurchaseInvoice>.Ok(purchase), StrictCycleOptions); });
        Assert.Contains("\"lines\"", JsonSerializer.Serialize(ApiResponse<PurchaseInvoice>.Ok(purchase), ApiJsonOptions));

        // 2. Sales Order (+ Convert)
        var order = await txSvc.CreateSalesOrderAsync(new CreateSalesOrderRequest(
            1, ordDocId, 1, today, today.AddDays(2), cust.Id, 1,
            [new SalesOrderLineInput(item.Id, 1m, 1170m, 0m)], "Order"), userId: 1);
        Assert.Contains("\"lines\"", JsonSerializer.Serialize(ApiResponse<SalesOrder>.Ok(order), ApiJsonOptions));

        // 3. Quotation
        var quotation = await extrasSvc.CreateQuotationAsync(new CreateQuotationRequest(
            1, qtnDocId, 1, today, today.AddDays(7), cust.Id, 1, "Quote",
            [new SalesOrderLineInput(item.Id, 1m, 1170m, 0m)]), userId: 1);
        Assert.Contains("\"lines\"", JsonSerializer.Serialize(ApiResponse<SalesQuotation>.Ok(quotation), ApiJsonOptions));

        // 4. Sales Invoice (Credit -> creates Receivable ageing)
        var invoice = await txSvc.CreateSalesAsync(new CreateSalesRequest(
            1, invDocId, 1, order.Id, false, today, cust.Id, 1, null, "Credit", null, 0m, 0m, false, "Sale",
            [new SalesLineInput(item.Id, 1, null, 1m, 0m, 1170m, 0m)]), userId: 1);
        Assert.True(invoice.IsPosted);
        Assert.Throws<JsonException>(() => { JsonSerializer.Serialize(ApiResponse<SalesInvoice>.Ok(invoice), StrictCycleOptions); });
        Assert.Contains("\"lines\"", JsonSerializer.Serialize(ApiResponse<SalesInvoice>.Ok(invoice), ApiJsonOptions));

        // 5. Stock Transfer (GD-01 -> GD-02)
        var transfer = await opsSvc.CreateStockTransferAsync(new CreateStockTransferRequest(
            1, trfDocId, 1, today, 1, 2, 2, "Rebalance",
            [new StockTransferLineInput(item.Id, null, 1m, 735m)]), userId: 1);
        Assert.True(transfer.IsPosted);
        Assert.Contains("\"lines\"", JsonSerializer.Serialize(ApiResponse<StockTransfer>.Ok(transfer), ApiJsonOptions));

        // 6. Receipt Voucher settling open BillAgeing
        var ageing = await db.BillAgeings.FirstAsync(a => a.SourceDocumentId == invoice.Id && a.PartyLedgerId == cust.LedgerId);
        var voucher = await txSvc.CreateVoucherAsync(new CreateVoucherRequest(
            1, recDocId, 1, VoucherType.Receipt, today, "REC-1", null, null, "Cash settled",
            [
                new VoucherLineInput(cashLed.Id, null, 100m, 0m, "Cash Dr"),
                new VoucherLineInput(cust.LedgerId, null, 0m, 100m, "Customer Cr")
            ],
            [new AgeingAllocationInput(ageing.Id, 100m)]), userId: 1);
        Assert.True(voucher.IsPosted);
        Assert.Throws<JsonException>(() => { JsonSerializer.Serialize(ApiResponse<Voucher>.Ok(voucher), StrictCycleOptions); });
        Assert.Contains("\"lines\"", JsonSerializer.Serialize(ApiResponse<Voucher>.Ok(voucher), ApiJsonOptions));
    }
}
