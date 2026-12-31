using Microsoft.EntityFrameworkCore;
using Ofa.Domain.Entities.Tenant;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Services;

/// <summary>
/// Ensures every tenant has ready-to-use Bill Print Formats and 1-Side / 2-Side Barcode Templates.
/// </summary>
public static class PrintTemplateSeeder
{
    public static async Task EnsureDefaultsAsync(TenantDbContext db, CancellationToken ct = default)
    {
        if (!await db.PrintTemplates.AnyAsync(ct))
        {
            db.PrintTemplates.AddRange(BuildDefaultPrintTemplates());
        }

        if (!await db.BarcodeTemplates.AnyAsync(ct))
        {
            db.BarcodeTemplates.AddRange(BuildDefaultBarcodeTemplates());
        }

        await db.SaveChangesAsync(ct);
    }

    public static List<PrintTemplate> BuildDefaultPrintTemplates() =>
    [
        new PrintTemplate
        {
            Code = "GST-CLASSIC-A4",
            Name = "GST Classic Tax Invoice (A4)",
            DocumentKind = "Sales",
            PaperSize = "A4",
            Orientation = "P",
            LayoutStyle = "CLASSIC",
            AccentColor = "#1e293b",
            FontSizePx = 12,
            IsDefault = true,
            IsActive = true,
            LayoutConfigJson = """
            {"headerTitle":"TAX INVOICE","showLogo":true,"logoText":"OFA","showCompanyAddress":true,"showGstin":true,"showCustomerGstin":true,"showCustomerAddress":true,"showCustomerPhone":true,"showItemCode":true,"showHsn":true,"showBatchNo":true,"showExpiry":false,"showMrp":true,"showDiscount":true,"showTaxable":true,"showTaxSplit":true,"showCess":true,"showCigCess":true,"showFreeQty":true,"showDescription":false,"showBankDetails":true,"showUpiQr":true,"upiId":"","showAmountInWords":true,"showTerms":true,"showDeclaration":true,"showSignature":true,"footerNote":"Thank you for your business!"}
            """
        },
        new PrintTemplate
        {
            Code = "MODERN-CLEAN-A4",
            Name = "Modern Clean Executive (A4)",
            DocumentKind = "Sales",
            PaperSize = "A4",
            Orientation = "P",
            LayoutStyle = "MODERN",
            AccentColor = "#2563eb",
            FontSizePx = 12,
            IsDefault = false,
            IsActive = true,
            LayoutConfigJson = """
            {"headerTitle":"INVOICE","showLogo":true,"logoText":"OFA","showCompanyAddress":true,"showGstin":true,"showCustomerGstin":true,"showCustomerAddress":true,"showCustomerPhone":true,"showItemCode":false,"showHsn":true,"showBatchNo":false,"showExpiry":false,"showMrp":false,"showDiscount":true,"showTaxable":true,"showTaxSplit":true,"showCess":true,"showCigCess":false,"showFreeQty":false,"showDescription":true,"showBankDetails":true,"showUpiQr":true,"upiId":"","showAmountInWords":true,"showTerms":true,"showDeclaration":false,"showSignature":true,"footerNote":"We appreciate your prompt payment."}
            """
        },
        new PrintTemplate
        {
            Code = "TALLY-HALF-A5",
            Name = "Tally Compact Voucher (A5)",
            DocumentKind = "Sales",
            PaperSize = "A5",
            Orientation = "P",
            LayoutStyle = "TALLY",
            AccentColor = "#0f766e",
            FontSizePx = 10,
            IsDefault = false,
            IsActive = true,
            LayoutConfigJson = """
            {"headerTitle":"TAX INVOICE","showLogo":false,"logoText":"","showCompanyAddress":true,"showGstin":true,"showCustomerGstin":true,"showCustomerAddress":true,"showCustomerPhone":true,"showItemCode":true,"showHsn":true,"showBatchNo":false,"showExpiry":false,"showMrp":false,"showDiscount":true,"showTaxable":true,"showTaxSplit":false,"showCess":false,"showCigCess":false,"showFreeQty":false,"showDescription":false,"showBankDetails":true,"showUpiQr":false,"upiId":"","showAmountInWords":true,"showTerms":false,"showDeclaration":true,"showSignature":true,"footerNote":"Subject to local jurisdiction."}
            """
        },
        new PrintTemplate
        {
            Code = "POS-THERMAL-80",
            Name = "Retail POS Thermal Roll (80mm)",
            DocumentKind = "Sales",
            PaperSize = "THERMAL_80",
            Orientation = "P",
            LayoutStyle = "POS",
            AccentColor = "#111827",
            FontSizePx = 11,
            IsDefault = false,
            IsActive = true,
            LayoutConfigJson = """
            {"headerTitle":"RETAIL CASH MEMO","showLogo":true,"logoText":"OFA","showCompanyAddress":true,"showGstin":true,"showCustomerGstin":false,"showCustomerAddress":false,"showCustomerPhone":true,"showItemCode":false,"showHsn":false,"showBatchNo":false,"showExpiry":false,"showMrp":true,"showDiscount":true,"showTaxable":false,"showTaxSplit":true,"showCess":false,"showCigCess":false,"showFreeQty":false,"showDescription":false,"showBankDetails":false,"showUpiQr":true,"upiId":"","showAmountInWords":false,"showTerms":false,"showDeclaration":false,"showSignature":false,"footerNote":"Goods once sold can be exchanged within 7 days with bill."}
            """
        },
        new PrintTemplate
        {
            Code = "POS-THERMAL-58",
            Name = "Compact Thermal Slip (58mm)",
            DocumentKind = "Sales",
            PaperSize = "THERMAL_58",
            Orientation = "P",
            LayoutStyle = "POS",
            AccentColor = "#111827",
            FontSizePx = 10,
            IsDefault = false,
            IsActive = true,
            LayoutConfigJson = """
            {"headerTitle":"CASH BILL","showLogo":false,"logoText":"","showCompanyAddress":true,"showGstin":true,"showCustomerGstin":false,"showCustomerAddress":false,"showCustomerPhone":false,"showItemCode":false,"showHsn":false,"showBatchNo":false,"showExpiry":false,"showMrp":true,"showDiscount":false,"showTaxable":false,"showTaxSplit":false,"showCess":false,"showCigCess":false,"showFreeQty":false,"showDescription":false,"showBankDetails":false,"showUpiQr":false,"upiId":"","showAmountInWords":false,"showTerms":false,"showDeclaration":false,"showSignature":false,"footerNote":"Thank You! Visit Again."}
            """
        },
        new PrintTemplate
        {
            Code = "PURCHASE-GRN-A4",
            Name = "Purchase Bill & GRN Voucher (A4)",
            DocumentKind = "Purchase",
            PaperSize = "A4",
            Orientation = "P",
            LayoutStyle = "CLASSIC",
            AccentColor = "#4338ca",
            FontSizePx = 12,
            IsDefault = true,
            IsActive = true,
            LayoutConfigJson = """
            {"headerTitle":"PURCHASE INVOICE / GRN","showLogo":true,"logoText":"OFA","showCompanyAddress":true,"showGstin":true,"showCustomerGstin":true,"showCustomerAddress":true,"showCustomerPhone":true,"showItemCode":true,"showHsn":true,"showBatchNo":true,"showExpiry":true,"showMrp":true,"showDiscount":true,"showTaxable":true,"showTaxSplit":true,"showCess":true,"showCigCess":true,"showFreeQty":true,"showDescription":false,"showBankDetails":false,"showUpiQr":false,"upiId":"","showAmountInWords":true,"showTerms":true,"showDeclaration":false,"showSignature":true,"footerNote":"Verified against physical stock receipt."}
            """
        }
    ];

    public static List<BarcodeTemplate> BuildDefaultBarcodeTemplates() =>
    [
        new BarcodeTemplate
        {
            Code = "STD-3UP-C128",
            Name = "Standard 3-Up Sticker (Code-128 · 38×25mm)",
            Symbology = "CODE128",
            LabelsPerRow = 3,
            WidthMm = 38m,
            HeightMm = 25m,
            IsDefault = true,
            LayoutConfigJson = """
            {"printMode":"ONE_SIDE","showBorder":true,"fontScale":1,"barcodeHeightMm":8,"side1":{"showCompany":true,"showItemName":true,"showItemCode":false,"showBarcode":true,"showQr":false,"showMrp":true,"showSalesRate":true,"showBatch":true,"showExpiry":false,"showVariant":false,"customText":""},"side2":{"showCompany":false,"showItemName":false,"showItemCode":false,"showBarcode":false,"showQr":false,"showMrp":false,"showSalesRate":false,"showBatch":false,"showExpiry":false,"showVariant":false,"customText":""}}
            """
        },
        new BarcodeTemplate
        {
            Code = "RETAIL-2UP-EAN13",
            Name = "Supermarket 2-Up EAN-13 (50×25mm)",
            Symbology = "EAN13",
            LabelsPerRow = 2,
            WidthMm = 50m,
            HeightMm = 25m,
            IsDefault = false,
            LayoutConfigJson = """
            {"printMode":"ONE_SIDE","showBorder":true,"fontScale":1,"barcodeHeightMm":9,"side1":{"showCompany":true,"showItemName":true,"showItemCode":true,"showBarcode":true,"showQr":false,"showMrp":true,"showSalesRate":true,"showBatch":false,"showExpiry":true,"showVariant":false,"customText":""},"side2":{"showCompany":false,"showItemName":false,"showItemCode":false,"showBarcode":false,"showQr":false,"showMrp":false,"showSalesRate":false,"showBatch":false,"showExpiry":false,"showVariant":false,"customText":""}}
            """
        },
        new BarcodeTemplate
        {
            Code = "GARMENT-2SIDE-FOLDV",
            Name = "Apparel 2-Side Vertical Fold Tag (76×30mm)",
            Symbology = "CODE128",
            LabelsPerRow = 2,
            WidthMm = 76m,
            HeightMm = 30m,
            IsDefault = false,
            LayoutConfigJson = """
            {"printMode":"TWO_SIDE_FOLD_V","showBorder":true,"fontScale":1,"barcodeHeightMm":9,"side1":{"showCompany":true,"showItemName":true,"showItemCode":true,"showBarcode":true,"showQr":false,"showMrp":false,"showSalesRate":false,"showBatch":false,"showExpiry":false,"showVariant":true,"customText":""},"side2":{"showCompany":false,"showItemName":true,"showItemCode":false,"showBarcode":false,"showQr":true,"showMrp":true,"showSalesRate":true,"showBatch":true,"showExpiry":false,"showVariant":false,"customText":"Inclusive of all taxes"}}
            """
        },
        new BarcodeTemplate
        {
            Code = "JEWEL-2SIDE-FOLDH",
            Name = "Butterfly / Jewellery 2-Side Horizontal Fold (35×50mm)",
            Symbology = "CODE128+QR",
            LabelsPerRow = 3,
            WidthMm = 35m,
            HeightMm = 50m,
            IsDefault = false,
            LayoutConfigJson = """
            {"printMode":"TWO_SIDE_FOLD_H","showBorder":true,"fontScale":0.9,"barcodeHeightMm":7,"side1":{"showCompany":true,"showItemName":true,"showItemCode":true,"showBarcode":true,"showQr":false,"showMrp":false,"showSalesRate":false,"showBatch":false,"showExpiry":false,"showVariant":false,"customText":""},"side2":{"showCompany":false,"showItemName":false,"showItemCode":false,"showBarcode":false,"showQr":true,"showMrp":true,"showSalesRate":true,"showBatch":true,"showExpiry":false,"showVariant":true,"customText":""}}
            """
        },
        new BarcodeTemplate
        {
            Code = "DUPLEX-2SIDE-SHEET",
            Name = "Two-Side Duplex Card Hang Tag (Front + Mirrored Back)",
            Symbology = "CODE39",
            LabelsPerRow = 3,
            WidthMm = 55m,
            HeightMm = 35m,
            IsDefault = false,
            LayoutConfigJson = """
            {"printMode":"TWO_SIDE_DUPLEX","showBorder":true,"fontScale":1,"barcodeHeightMm":9,"side1":{"showCompany":true,"showItemName":true,"showItemCode":true,"showBarcode":true,"showQr":false,"showMrp":false,"showSalesRate":false,"showBatch":false,"showExpiry":false,"showVariant":true,"customText":""},"side2":{"showCompany":true,"showItemName":true,"showItemCode":false,"showBarcode":false,"showQr":true,"showMrp":true,"showSalesRate":true,"showBatch":true,"showExpiry":true,"showVariant":false,"customText":"Exchange within 7 days"}}
            """
        },
        new BarcodeTemplate
        {
            Code = "QR-COMPACT-1UP",
            Name = "Thermal QR + Batch Roll (50×30mm)",
            Symbology = "QR",
            LabelsPerRow = 1,
            WidthMm = 50m,
            HeightMm = 30m,
            IsDefault = false,
            LayoutConfigJson = """
            {"printMode":"ONE_SIDE","showBorder":false,"fontScale":1,"barcodeHeightMm":11,"side1":{"showCompany":true,"showItemName":true,"showItemCode":true,"showBarcode":true,"showQr":true,"showMrp":true,"showSalesRate":true,"showBatch":true,"showExpiry":true,"showVariant":false,"customText":""},"side2":{"showCompany":false,"showItemName":false,"showItemCode":false,"showBarcode":false,"showQr":false,"showMrp":false,"showSalesRate":false,"showBatch":false,"showExpiry":false,"showVariant":false,"customText":""}}
            """
        }
    ];
}
