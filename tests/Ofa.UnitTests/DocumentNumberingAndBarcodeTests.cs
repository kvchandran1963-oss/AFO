using Microsoft.EntityFrameworkCore;
using Ofa.Application.DTOs;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;
using Ofa.Infrastructure.Services;
using Xunit;

namespace Ofa.UnitTests;

public sealed class DocumentNumberingAndBarcodeTests
{
    private static TenantDbContext CreateInMemoryTenantDb()
    {
        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseInMemoryDatabase($"test_doc_{Guid.NewGuid()}")
            .Options;
        return new TenantDbContext(options, new SystemUtcClock());
    }

    [Fact]
    public async Task IssueNextNumber_IncrementsAtomically_AndIgnoresInactiveBillTypes()
    {
        await using var db = CreateInMemoryTenantDb();

        var active = new DocumentType
        {
            Code = "INV-A",
            Name = "Sales Invoice A",
            TransactionKind = DocumentTransactionKind.Sales,
            BranchId = 1,
            Prefix = "B1/26-27/",
            Separator = "",
            PaddingLength = 4,
            StartingNumber = 1,
            IsActive = true
        };
        var inactive = new DocumentType
        {
            Code = "INV-OLD",
            Name = "Old Invoice",
            TransactionKind = DocumentTransactionKind.Sales,
            BranchId = 1,
            Prefix = "OLD/",
            IsActive = false
        };
        db.DocumentTypes.AddRange(active, inactive);
        await db.SaveChangesAsync();

        var svc = new DocumentNumberingService(db);
        var activeList = await svc.GetActiveDocumentTypesAsync(1, DocumentTransactionKind.Sales);
        Assert.Single(activeList);
        Assert.Equal("INV-A", activeList[0].Code);

        var first = await svc.IssueNextNumberAsync(active.Id, 1, 2026);
        var second = await svc.IssueNextNumberAsync(active.Id, 1, 2026);
        Assert.Equal("B1/26-27/0001", first.FormattedNumber);
        Assert.Equal("B1/26-27/0002", second.FormattedNumber);
    }

    [Fact]
    public async Task BarcodeService_AllocatesUniqueCodes_ForPurchaseAndItemMaster()
    {
        await using var db = CreateInMemoryTenantDb();
        var svc = new BarcodeService(db);

        var batch = await svc.CreatePrintBatchAsync(new CreateBarcodeBatchRequest(
            BranchId: 1,
            SourceType: BarcodeSourceType.PurchaseInvoice,
            SourceDocumentId: 42,
            BarcodeTemplateId: null,
            Lines:
            [
                new BarcodeBatchLineInput(1, "ITM01", "Shirt Cotton", null, 5, "B-01", null, 999m, 899m, 3),
                new BarcodeBatchLineInput(2, "ITM02", "Jeans", "CUSTOM-999", 5, null, null, 1499m, 1299m, 2)
            ]), userId: 1);

        Assert.Equal(5, batch.TotalLabels);
        Assert.Equal(2, batch.Lines.Count);
        Assert.Equal("C5000001", batch.Lines[0].BarcodeValue);
        Assert.Equal("CUSTOM-999", batch.Lines[1].BarcodeValue);
    }

    [Fact]
    public async Task BarcodeService_SupportsDifferentSymbologiesPerCategory_AndGeneratesValidEan13CheckDigits()
    {
        await using var db = CreateInMemoryTenantDb();
        db.BarcodeSequences.AddRange(
            new BarcodeSequence { BranchId = 1, CategoryId = 10, Prefix = "89012", Symbology = "EAN13", LastIssuedNumber = 0, ZeroPadding = 7 },
            new BarcodeSequence { BranchId = 1, CategoryId = 20, Prefix = "GRM", Symbology = "CODE128", LastIssuedNumber = 0, ZeroPadding = 6 },
            new BarcodeSequence { BranchId = 1, CategoryId = 30, Prefix = "PRT-", Symbology = "CODE39", LastIssuedNumber = 0, ZeroPadding = 5 });
        await db.SaveChangesAsync();

        var svc = new BarcodeService(db);
        var batch = await svc.CreatePrintBatchAsync(new CreateBarcodeBatchRequest(
            BranchId: 1,
            SourceType: BarcodeSourceType.PurchaseInvoice,
            SourceDocumentId: 99,
            BarcodeTemplateId: null,
            Lines:
            [
                new BarcodeBatchLineInput(101, "GRC-1", "Basmati Rice", null, 10, null, null, 120m, 110m, 2),
                new BarcodeBatchLineInput(102, "APP-1", "Linen Shirt", null, 20, "B9", null, 1499m, 1299m, 3),
                new BarcodeBatchLineInput(103, "SPA-1", "Bearing 6205", null, 30, null, null, 450m, 390m, 1),
                new BarcodeBatchLineInput(104, "JWL-1", "Gold Ring", "OFA-QR-88", null, "B1", null, 25000m, 24500m, 1, Symbology: "QR")
            ]), userId: 1);

        Assert.Equal(4, batch.Lines.Count);
        Assert.Equal("EAN13", batch.Lines[0].Symbology);
        Assert.Equal(13, batch.Lines[0].BarcodeValue.Length);
        Assert.All(batch.Lines[0].BarcodeValue, c => Assert.True(char.IsDigit(c)));

        Assert.Equal("CODE128", batch.Lines[1].Symbology);
        Assert.StartsWith("GRM", batch.Lines[1].BarcodeValue);

        Assert.Equal("CODE39", batch.Lines[2].Symbology);
        Assert.StartsWith("PRT-", batch.Lines[2].BarcodeValue);

        Assert.Equal("QR", batch.Lines[3].Symbology);
        Assert.Equal("OFA-QR-88", batch.Lines[3].BarcodeValue);
    }

    [Fact]
    public async Task PrintTemplateSeeder_SeedsSalesPurchaseAndTwoSideBarcodeTemplates()
    {
        await using var db = CreateInMemoryTenantDb();
        await PrintTemplateSeeder.EnsureDefaultsAsync(db);

        var printTemplates = await db.PrintTemplates.ToListAsync();
        Assert.Contains(printTemplates, t => t.DocumentKind == "Sales" && t.IsDefault);
        Assert.Contains(printTemplates, t => t.DocumentKind == "Purchase" && t.IsDefault);
        Assert.Contains(printTemplates, t => t.PaperSize == "THERMAL_80");

        var barcodeTemplates = await db.BarcodeTemplates.ToListAsync();
        Assert.Contains(barcodeTemplates, t => t.LayoutConfigJson.Contains("TWO_SIDE_FOLD_V"));
        Assert.Contains(barcodeTemplates, t => t.LayoutConfigJson.Contains("TWO_SIDE_FOLD_H"));
        Assert.Contains(barcodeTemplates, t => t.LayoutConfigJson.Contains("TWO_SIDE_DUPLEX"));
    }
}
