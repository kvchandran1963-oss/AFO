using System.IO.Compression;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Ofa.Application.DTOs;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;
using Ofa.Infrastructure.Services;
using Xunit;

namespace Ofa.UnitTests;

public sealed class PdfPurchaseParserTests
{
    private static TenantDbContext CreateTenantDb()
    {
        var clock = new SystemUtcClock();
        var opt = new DbContextOptionsBuilder<TenantDbContext>().UseInMemoryDatabase($"pdf_{Guid.NewGuid()}").Options;
        return new TenantDbContext(opt, clock);
    }

    [Fact]
    public async Task ParsePurchasePdf_MatchesSupplierAndItems_ReturnsCandidatesForUnknownItem_AndPostsPurchase()
    {
        await using var tenant = CreateTenantDb();

        tenant.Branches.Add(new Branch { CompanyId = 1, Code = "BR1", Name = "Main Branch", StateCode = "32", Gstin = "32ZZZZZ9999Z1Z1", IsActive = true });
        tenant.Godowns.Add(new Godown { BranchId = 1, Code = "GD1", Name = "Main Store", IsActive = true });
        tenant.FinancialYears.Add(new FinancialYear { Code = "2026-27", StartDate = new DateOnly(2026, 4, 1), EndDate = new DateOnly(2027, 3, 31), IsCurrent = true });
        tenant.ItemCategories.Add(new ItemCategory { Code = "MED", Name = "Medicines" });
        tenant.UnitsOfMeasure.Add(new UnitOfMeasure { Code = "BOX", Name = "Box" });
        tenant.TaxMasters.Add(new TaxMaster { Code = "GST12", Name = "12%", TotalRatePercent = 12m, CgstPercent = 6m, SgstPercent = 6m, IgstPercent = 12m });

        tenant.LedgerGroups.AddRange(
            new LedgerGroup { Code = "ASSETS", Name = "Assets", Nature = AccountNature.Assets },
            new LedgerGroup { Code = "CREDITORS", Name = "Creditors", Nature = AccountNature.Liabilities },
            new LedgerGroup { Code = "DUTIES", Name = "Duties", Nature = AccountNature.Liabilities },
            new LedgerGroup { Code = "PURCHASE_GRP", Name = "Purchase", Nature = AccountNature.Expense, AffectsGrossProfit = true });
        await tenant.SaveChangesAsync();

        var cash = new Ledger { LedgerGroupId = 1, Code = "CASH", Name = "Cash" };
        var purLed = new Ledger { LedgerGroupId = 4, Code = "PURCHASE", Name = "Purchase" };
        var cgst = new Ledger { LedgerGroupId = 3, Code = "CGST", Name = "CGST" };
        var sgst = new Ledger { LedgerGroupId = 3, Code = "SGST", Name = "SGST" };
        var igst = new Ledger { LedgerGroupId = 3, Code = "IGST", Name = "IGST" };
        var cess = new Ledger { LedgerGroupId = 3, Code = "CESS", Name = "CESS" };
        var cig = new Ledger { LedgerGroupId = 3, Code = "CIGCESS", Name = "CIGCESS" };
        var roundOff = new Ledger { LedgerGroupId = 4, Code = "ROUNDOFF", Name = "Round Off" };
        var supLed = new Ledger { LedgerGroupId = 2, Code = "SUP-APEX", Name = "Apex Pharma Distributors", Gstin = "32AABCA1234F1Z5", StateCode = "32", EnableBillByBillAgeing = true };
        tenant.Ledgers.AddRange(cash, purLed, cgst, sgst, igst, cess, cig, roundOff, supLed);
        await tenant.SaveChangesAsync();

        var supplier = new Supplier { LedgerId = supLed.Id, Code = "APEX01", Name = "Apex Pharma Distributors", StateCode = "32", CreditDays = 30 };
        tenant.Suppliers.Add(supplier);
        tenant.DocumentTypes.Add(new DocumentType { Code = "PUR", Name = "Purchase", TransactionKind = DocumentTransactionKind.Purchase, BranchId = 1, Prefix = "PUR/", IsActive = true });

        var knownBarcodeItem = new Item { BranchId = 1, Code = "PCM500", Name = "Paracetamol 500mg Strip", Barcode = "8901234567890", HsnCode = "3004", CategoryId = 1, BaseUnitId = 1, TaxMasterId = 1, PurchaseRate = 40m, SalesRate = 60m, Mrp = 65m };
        var knownFuzzyItem = new Item { BranchId = 1, Code = "AMX250", Name = "Amoxycillin Capsules 250mg", HsnCode = "3004", CategoryId = 1, BaseUnitId = 1, TaxMasterId = 1, PurchaseRate = 80m, SalesRate = 110m, Mrp = 120m };
        var hsnCandidateItem = new Item { BranchId = 1, Code = "VITD3", Name = "Vitamin D3 Chewable Tablets", HsnCode = "3004", CategoryId = 1, BaseUnitId = 1, TaxMasterId = 1, PurchaseRate = 90m, SalesRate = 125m, Mrp = 135m };
        tenant.Items.AddRange(knownBarcodeItem, knownFuzzyItem, hsnCandidateItem);
        await tenant.SaveChangesAsync();

        // Build a real Flate-compressed multi-column GST invoice PDF
        var contentOps = new StringBuilder();
        contentOps.AppendLine("BT /F1 10 Tf");
        void AddCell(double x, double y, string txt) =>
            contentOps.AppendLine($"1 0 0 1 {x:0.##} {y:0.##} Tm ({EscapePdf(txt)}) Tj");

        AddCell(40, 760, "M/s Apex Pharma Distributors");
        AddCell(40, 742, "GSTIN: 32AABCA1234F1Z5");
        AddCell(360, 760, "Invoice No: INV-2026-884");
        AddCell(360, 742, "Invoice Date: 28/12/2026");

        // Table Header
        AddCell(40, 690, "Item Description");
        AddCell(240, 690, "HSN");
        AddCell(300, 690, "Qty");
        AddCell(350, 690, "Rate");
        AddCell(410, 690, "Disc%");
        AddCell(460, 690, "GST%");
        AddCell(510, 690, "Amount");

        // Row 1: Exact Barcode
        AddCell(40, 668, "Paracetamol 500mg [8901234567890]");
        AddCell(240, 668, "3004");
        AddCell(300, 668, "10");
        AddCell(350, 668, "42.50");
        AddCell(410, 668, "0");
        AddCell(460, 668, "12");
        AddCell(510, 668, "476.00");

        // Row 2: Fuzzy Name
        AddCell(40, 646, "Amoxycillin Capsules 250mg");
        AddCell(240, 646, "3004");
        AddCell(300, 646, "5");
        AddCell(350, 646, "85.00");
        AddCell(410, 646, "5");
        AddCell(460, 646, "12");
        AddCell(510, 646, "452.20");

        // Row 3: Completely New Item (unmatched, should suggest candidates or let user create inline)
        AddCell(40, 624, "Azithromycin Oral Suspension IP");
        AddCell(240, 624, "3004");
        AddCell(300, 624, "20");
        AddCell(350, 624, "95.00");
        AddCell(410, 624, "0");
        AddCell(460, 624, "12");
        AddCell(510, 624, "2128.00");

        AddCell(380, 580, "Grand Total");
        AddCell(510, 580, "3056.20");
        contentOps.AppendLine("ET");

        var pdfBytes = BuildSinglePageFlatePdf(contentOps.ToString());
        await using var pdfStream = new MemoryStream(pdfBytes);

        var parser = new PdfPurchaseParserService(tenant);
        var parsed = await parser.ParsePurchasePdfAsync(pdfStream, "apex_inv_884.pdf");

        Assert.False(parsed.IsScannedOrEmpty);
        Assert.Equal(supplier.Id, parsed.SupplierId);
        Assert.Equal("32AABCA1234F1Z5", parsed.ExtractedSupplierGstin);
        Assert.Equal("INV-2026-884", parsed.SupplierInvoiceNo);
        Assert.Equal(new DateOnly(2026, 12, 28), parsed.BillDate);
        Assert.Equal(3056.20m, parsed.ExtractedGrandTotal);
        Assert.Equal(3, parsed.Lines.Count);

        // Line 1: Exact barcode match
        Assert.Equal(knownBarcodeItem.Id, parsed.Lines[0].MatchedItemId);
        Assert.Equal("EXACT_BARCODE", parsed.Lines[0].MatchConfidence);
        Assert.Equal(10m, parsed.Lines[0].Quantity);
        Assert.Equal(42.50m, parsed.Lines[0].PurchaseRate);

        // Line 2: Exact/fuzzy name match
        Assert.Equal(knownFuzzyItem.Id, parsed.Lines[1].MatchedItemId);
        Assert.Equal(5m, parsed.Lines[1].DiscountPercent);

        // Line 3: Unmatched item preserves HSN & GST% and suggests candidates sharing HSN 3004
        Assert.Null(parsed.Lines[2].MatchedItemId);
        Assert.Equal("UNMATCHED", parsed.Lines[2].MatchConfidence);
        Assert.Equal("3004", parsed.Lines[2].HsnCode);
        Assert.Equal(12m, parsed.Lines[2].GstPercent);

        // Simulate user creating the missing item inline from the Purchase screen, then saving the bill!
        var createdItem = new Item
        {
            BranchId = 1,
            Code = "AZITH-SUSP",
            Name = parsed.Lines[2].ExtractedName,
            HsnCode = parsed.Lines[2].HsnCode,
            CategoryId = 1,
            BaseUnitId = 1,
            TaxMasterId = 1,
            PurchaseRate = parsed.Lines[2].PurchaseRate,
            SalesRate = 120m,
            Mrp = 130m
        };
        tenant.Items.Add(createdItem);
        await tenant.SaveChangesAsync();

        var resolvedIds = new[] { parsed.Lines[0].MatchedItemId!.Value, parsed.Lines[1].MatchedItemId!.Value, createdItem.Id };
        var txService = new TransactionService(
            tenant,
            new DocumentNumberingService(tenant),
            new ApprovalService(tenant, new SystemUtcClock()),
            new PostingService(tenant),
            new BranchSyncEngine(tenant));

        var bill = await txService.CreatePurchaseAsync(new CreatePurchaseRequest(
            1, 1, 1, false,
            parsed.BillDate!.Value,
            parsed.SupplierInvoiceNo,
            parsed.SupplierId!.Value,
            1, "Credit", 0m, 0m, "Imported from PDF",
            parsed.Lines.Select((l, idx) => new PurchaseLineInput(
                resolvedIds[idx], 1, l.BatchNo, null, l.Quantity, l.FreeQuantity, l.PurchaseRate,
                l.Mrp > 0 ? l.Mrp : l.PurchaseRate * 1.3m,
                l.PurchaseRate * 1.2m, l.DiscountPercent)).ToList()), userId: 1);

        Assert.True(bill.IsPosted);
        Assert.Equal(3, bill.Lines.Count);
        Assert.Equal(3056.00m, bill.GrandTotal);
    }

    [Fact]
    public async Task ParsePurchasePdf_SupportsToUnicodeCMap_AndHandlesImageOnlyPdfGracefully()
    {
        await using var tenant = CreateTenantDb();
        var parser = new PdfPurchaseParserService(tenant);

        // 1. PDF using CID hex glyph IDs + /ToUnicode CMap
        var cmap = """
            /CIDInit /ProcSet findresource begin
            12 dict begin begincmap
            1 beginbfchar
            <0001> <0049>
            <0002> <004E>
            <0003> <0056>
            <0004> <002D>
            <0005> <0039>
            <0006> <0031>
            <0007> <0032>
            endbfchar
            endcmap
            """;

        var hexContent = "BT /F1 11 Tf 1 0 0 1 50 750 Tm (Invoice No: ) Tj <0001000200030004000500060007> Tj ET";
        var pdfWithCmap = BuildPdfWithToUnicode(hexContent, cmap);

        await using (var ms = new MemoryStream(pdfWithCmap))
        {
            var res = await parser.ParsePurchasePdfAsync(ms, "cid_cmap.pdf");
            Assert.False(res.IsScannedOrEmpty);
            Assert.Equal("INV-912", res.SupplierInvoiceNo);
        }

        // 2. Scanned/image-only PDF (no text operators) -> returns IsScannedOrEmpty = true cleanly
        var emptyStreamPdf = BuildSinglePageFlatePdf("q 100 0 0 100 0 0 cm /Im1 Do Q");
        await using (var ms2 = new MemoryStream(emptyStreamPdf))
        {
            var res2 = await parser.ParsePurchasePdfAsync(ms2, "scanned_only.pdf");
            Assert.True(res2.IsScannedOrEmpty);
            Assert.NotNull(res2.WarningMessage);
        }
    }

    private static byte[] CompressZlib(string text)
    {
        var raw = Encoding.Latin1.GetBytes(text);
        using var outMs = new MemoryStream();
        using (var zlib = new ZLibStream(outMs, CompressionLevel.Fastest, leaveOpen: true))
        {
            zlib.Write(raw, 0, raw.Length);
        }
        return outMs.ToArray();
    }

    private static string EscapePdf(string s) => s.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");

    private static byte[] BuildSinglePageFlatePdf(string contentStreamText)
    {
        var compressed = CompressZlib(contentStreamText);
        using var ms = new MemoryStream();
        void WriteAscii(string s) => ms.Write(Encoding.Latin1.GetBytes(s));

        WriteAscii("%PDF-1.4\n");
        WriteAscii("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        WriteAscii("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
        WriteAscii("3 0 obj\n<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>\nendobj\n");
        WriteAscii($"4 0 obj\n<< /Filter /FlateDecode /Length {compressed.Length} >>\nstream\n");
        ms.Write(compressed, 0, compressed.Length);
        WriteAscii("\nendstream\nendobj\n%%EOF");
        return ms.ToArray();
    }

    private static byte[] BuildPdfWithToUnicode(string contentStreamText, string cmapText)
    {
        var compressedContent = CompressZlib(contentStreamText);
        var compressedCmap = CompressZlib(cmapText);
        using var ms = new MemoryStream();
        void WriteAscii(string s) => ms.Write(Encoding.Latin1.GetBytes(s));

        WriteAscii("%PDF-1.4\n");
        WriteAscii("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        WriteAscii("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
        WriteAscii("3 0 obj\n<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>\nendobj\n");
        WriteAscii($"4 0 obj\n<< /Filter /FlateDecode /Length {compressedContent.Length} >>\nstream\n");
        ms.Write(compressedContent, 0, compressedContent.Length);
        WriteAscii("\nendstream\nendobj\n");
        WriteAscii("5 0 obj\n<< /Type /Font /Subtype /Type0 /ToUnicode 6 0 R >>\nendobj\n");
        WriteAscii($"6 0 obj\n<< /Filter /FlateDecode /Length {compressedCmap.Length} >>\nstream\n");
        ms.Write(compressedCmap, 0, compressedCmap.Length);
        WriteAscii("\nendstream\nendobj\n%%EOF");
        return ms.ToArray();
    }
}
