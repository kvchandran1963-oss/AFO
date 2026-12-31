using Ofa.Domain.Common;
using Ofa.Domain.Enums;

namespace Ofa.Domain.Entities.Tenant;

/// <summary>
/// Replaces legacy set_billtype with branch/FY-aware configuration and strict active filtering.
/// </summary>
public sealed class DocumentType : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? RegionalName { get; set; }
    public DocumentTransactionKind TransactionKind { get; set; }
    public long? BranchId { get; set; }
    public long? DefaultGodownId { get; set; }
    public long? DefaultCashLedgerId { get; set; }
    public long? DefaultBankLedgerId { get; set; }
    public string Prefix { get; set; } = string.Empty;
    public string Separator { get; set; } = "/";
    public string Suffix { get; set; } = string.Empty;
    public int PaddingLength { get; set; } = 5;
    public int StartingNumber { get; set; } = 1;
    public string? PrintFormatCode { get; set; }
    public string? RateTier { get; set; } // MRP, SalesRate, Wholesale, MinRate
    public bool IsPos { get; set; }
    public bool ResetPerFinancialYear { get; set; } = true;
    public bool IsDefaultForBranch { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// Atomic sequence counter per DocumentType + Branch + FinancialYear (prevents string-parsing & duplicate invoice bugs).
/// </summary>
public sealed class DocumentSequence : BaseEntity
{
    public long DocumentTypeId { get; set; }
    public long BranchId { get; set; }
    public long FinancialYearId { get; set; }
    public long LastIssuedNumber { get; set; }

    public DocumentType? DocumentType { get; set; }
}

public sealed class TaxMaster : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal TotalRatePercent { get; set; }
    public decimal CgstPercent { get; set; }
    public decimal SgstPercent { get; set; }
    public decimal IgstPercent { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class CessMaster : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public CessCalculationType CalculationType { get; set; } = CessCalculationType.Percentage;
    public decimal RatePercent { get; set; }
    public decimal FixedAmountPerUnit { get; set; }
    public bool IsCigaretteCess { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class HsnCode : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public long? DefaultTaxMasterId { get; set; }
    public long? DefaultCessMasterId { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// Governs automated replication from one branch to another (e.g. Branch 1 -> Branch 2 at 70% rate, excluding exempt items).
/// </summary>
public sealed class BranchSyncRule : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public long SourceBranchId { get; set; }
    public long TargetBranchId { get; set; }
    public BranchSyncEntityType EntityType { get; set; }
    public BranchSyncFilterMode FilterMode { get; set; } = BranchSyncFilterMode.AllEligible;
    public RateAdjustmentMode RateAdjustmentMode { get; set; } = RateAdjustmentMode.KeepSame;
    public decimal RatePercent { get; set; } = 100m; // e.g. 70.00 = cut rate to 70%
    public bool ScalePurchaseRate { get; set; }
    public bool ScaleSalesRate { get; set; } = true;
    public bool ScaleLandingCost { get; set; }
    public bool ScaleMrp { get; set; }
    public bool AutoPostInTargetBranch { get; set; } = true;
    public int Priority { get; set; } = 100;
    public bool IsActive { get; set; } = true;

    public ICollection<BranchSyncRuleFilter> Filters { get; set; } = [];
    public ICollection<BranchSyncRuleOverride> Overrides { get; set; } = [];
}

public sealed class BranchSyncRuleFilter : BaseEntity
{
    public long BranchSyncRuleId { get; set; }
    public string FilterTargetType { get; set; } = string.Empty; // Category | ItemType | Brand | Item
    public long TargetRecordId { get; set; }

    public BranchSyncRule? BranchSyncRule { get; set; }
}

/// <summary>
/// Item or category level exception inside a BranchSyncRule (e.g. keep 100% rate or never sync).
/// </summary>
public sealed class BranchSyncRuleOverride : BaseEntity
{
    public long BranchSyncRuleId { get; set; }
    public string TargetType { get; set; } = "Item"; // Item | Category
    public long TargetRecordId { get; set; }
    public SyncOverrideAction Action { get; set; } = SyncOverrideAction.SyncWithCustomRate;
    public decimal? CustomRatePercent { get; set; }

    public BranchSyncRule? BranchSyncRule { get; set; }
}

public sealed class BranchSyncLog : BaseEntity
{
    public long BranchSyncRuleId { get; set; }
    public long SourceBranchId { get; set; }
    public long TargetBranchId { get; set; }
    public BranchSyncEntityType EntityType { get; set; }
    public long SourceRecordId { get; set; }
    public long? TargetRecordId { get; set; }
    public string Outcome { get; set; } = string.Empty; // Synced | Skipped | Failed
    public decimal? AppliedRatePercent { get; set; }
    public string? Details { get; set; }
}

public sealed class BarcodeSequence : BaseEntity
{
    public long? BranchId { get; set; }
    public long? CategoryId { get; set; }
    public string Prefix { get; set; } = "OFA";
    public string Symbology { get; set; } = "CODE128"; // CODE128 | EAN13 | CODE39 | QR | CODE128+QR
    public long LastIssuedNumber { get; set; }
    public int ZeroPadding { get; set; } = 6;
}

public sealed class PrintTemplate : BaseEntity
{
    public long? BranchId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string DocumentKind { get; set; } = "Sales"; // Sales | Purchase | SalesReturn | Quotation | All
    public string PaperSize { get; set; } = "A4"; // A4 | A5 | THERMAL_80 | THERMAL_58
    public string Orientation { get; set; } = "P"; // P | L
    public string LayoutStyle { get; set; } = "CLASSIC"; // CLASSIC | MODERN | TALLY | POS
    public string AccentColor { get; set; } = "#1e293b";
    public int FontSizePx { get; set; } = 12;
    public string LayoutConfigJson { get; set; } = "{}";
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class BarcodeTemplate : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Symbology { get; set; } = "CODE128"; // CODE128, EAN13, QR
    public int LabelsPerRow { get; set; } = 3;
    public decimal WidthMm { get; set; } = 38m;
    public decimal HeightMm { get; set; } = 25m;
    public string LayoutConfigJson { get; set; } = "{}";
    public bool IsDefault { get; set; }
}

public sealed class BarcodePrintBatch : BaseEntity
{
    public long BranchId { get; set; }
    public BarcodeSourceType SourceType { get; set; }
    public long? SourceDocumentId { get; set; }
    public long BarcodeTemplateId { get; set; }
    public string BatchNumber { get; set; } = string.Empty;
    public int TotalLabels { get; set; }

    public ICollection<BarcodePrintItem> Items { get; set; } = [];
}

public sealed class BarcodePrintItem : BaseEntity
{
    public long BarcodePrintBatchId { get; set; }
    public long ItemId { get; set; }
    public string ItemCode { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty;
    public string BarcodeValue { get; set; } = string.Empty;
    public string Symbology { get; set; } = "CODE128";
    public string? BatchNo { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    public decimal Mrp { get; set; }
    public decimal SalesRate { get; set; }
    public int Quantity { get; set; }

    public BarcodePrintBatch? Batch { get; set; }
}

/// <summary>
/// Per-branch or per-company encrypted GSP/NIC credentials for E-Way Bill and E-Invoice.
/// </summary>
public sealed class GstComplianceConfig : BaseEntity
{
    public long? BranchId { get; set; }
    public string GspProvider { get; set; } = "NIC";
    public string Environment { get; set; } = "Sandbox"; // Sandbox | Production
    public string Gstin { get; set; } = string.Empty;
    public string EncryptedClientId { get; set; } = string.Empty;
    public string EncryptedClientSecret { get; set; } = string.Empty;
    public string EncryptedUsername { get; set; } = string.Empty;
    public string EncryptedPassword { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public sealed class EInvoiceRecord : BaseEntity
{
    public long BranchId { get; set; }
    public long SourceDocumentId { get; set; }
    public string SourceDocumentNumber { get; set; } = string.Empty;
    public EInvoiceSupplyType SupplyType { get; set; }
    public string? Irn { get; set; }
    public string? AckNumber { get; set; }
    public DateTime? AckDateUtc { get; set; }
    public string? SignedQrCode { get; set; }
    public string Status { get; set; } = "Pending"; // Pending | Generated | Cancelled | Failed
    public string? RequestPayloadJson { get; set; }
    public string? ResponsePayloadJson { get; set; }
    public string? ErrorMessage { get; set; }
}

public sealed class EWayBillRecord : BaseEntity
{
    public long BranchId { get; set; }
    public string SourceKind { get; set; } = "Sales"; // Sales | StockTransfer | PurchaseReturn
    public long SourceDocumentId { get; set; }
    public string SourceDocumentNumber { get; set; } = string.Empty;
    public string? EwbNumber { get; set; }
    public DateTime? EwbDateUtc { get; set; }
    public DateTime? ValidUntilUtc { get; set; }
    public EWayTransportMode TransportMode { get; set; } = EWayTransportMode.Road;
    public string? VehicleNumber { get; set; }
    public string? TransporterId { get; set; }
    public string? TransporterName { get; set; }
    public int DistanceKm { get; set; }
    public string Status { get; set; } = "Pending";
    public string? RequestPayloadJson { get; set; }
    public string? ResponsePayloadJson { get; set; }
    public string? ErrorMessage { get; set; }
}

public sealed class AuditLog : BaseEntity
{
    public long? BranchId { get; set; }
    public string EntityName { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty; // Insert | Update | Delete
    public string? ChangesJson { get; set; }
}
