using Ofa.Domain.Common;
using Ofa.Domain.Enums;

namespace Ofa.Domain.Entities.Tenant;

// ============================================================
// 1. QUOTATIONS, DELIVERY NOTES (BOOKINGS) & VAN LOADSHEETS
// ============================================================
public sealed class SalesQuotation : BranchScopedEntity
{
    public long DocumentTypeId { get; set; }
    public long FinancialYearId { get; set; }
    public string QuotationNumber { get; set; } = string.Empty;
    public DateOnly QuotationDate { get; set; }
    public DateOnly? ValidUntilDate { get; set; }
    public long CustomerId { get; set; }
    public long GodownId { get; set; }
    public decimal TaxableTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal CessTotal { get; set; }
    public decimal RoundOff { get; set; }
    public decimal GrandTotal { get; set; }
    public string Status { get; set; } = "Open"; // Open | Accepted | Converted | Expired | Cancelled
    public long? ConvertedSalesInvoiceId { get; set; }
    public string? Notes { get; set; }

    public string? BillingName { get; set; }
    public string? CustomerPhone { get; set; }
    public string SupplyType { get; set; } = "B2C";
    public string TaxMode { get; set; } = "Excluded";
    public string PriceTier { get; set; } = "SalesRate";
    public string PaymentMode { get; set; } = "Credit";
    public long? TransporterId { get; set; }
    public long? CostCentreId { get; set; }
    public long? AgentId { get; set; }
    public long? SalesmanId { get; set; }
    public long? AreaId { get; set; }
    public long? RouteId { get; set; }
    public string? ReferenceNumber { get; set; }
    public string? VehicleNumber { get; set; }
    public string? TransportMode { get; set; }
    public decimal CoolieAmount { get; set; }
    public decimal FreightAmount { get; set; }
    public decimal OtherCharges { get; set; }
    public string? ShippingName { get; set; }
    public string? ShippingAddress { get; set; }
    public string? ShippingGstin { get; set; }
    public string? ShippingStateCode { get; set; }
    public string? PaymentTerms { get; set; }
    public string? AdditionalLedgersJson { get; set; }

    public ICollection<SalesQuotationLine> Lines { get; set; } = [];
}

public sealed class SalesQuotationLine : BaseEntity
{
    public long SalesQuotationId { get; set; }
    public long ItemId { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal GstPercent { get; set; }
    public decimal CgstAmount { get; set; }
    public decimal SgstAmount { get; set; }
    public decimal IgstAmount { get; set; }
    public decimal CessAmount { get; set; }
    public decimal LineTotal { get; set; }

    public SalesQuotation? SalesQuotation { get; set; }
}

public sealed class DeliveryNote : BranchScopedEntity
{
    public long DocumentTypeId { get; set; }
    public long FinancialYearId { get; set; }
    public string DeliveryNumber { get; set; } = string.Empty;
    public DateOnly DeliveryDate { get; set; }
    public long CustomerId { get; set; }
    public long GodownId { get; set; }
    public long? TransporterId { get; set; }
    public string? VehicleNumber { get; set; }
    public string? DeliverySiteAddress { get; set; }
    public string Status { get; set; } = "Dispatched"; // Dispatched | Delivered | Billed | Cancelled
    public long? BilledSalesInvoiceId { get; set; }
    public string? Remarks { get; set; }

    public ICollection<DeliveryNoteLine> Lines { get; set; } = [];
}

public sealed class DeliveryNoteLine : BaseEntity
{
    public long DeliveryNoteId { get; set; }
    public long ItemId { get; set; }
    public string? BatchNo { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitRate { get; set; }

    public DeliveryNote? DeliveryNote { get; set; }
}

public sealed class Loadsheet : BranchScopedEntity
{
    public string LoadsheetNumber { get; set; } = string.Empty;
    public DateOnly DispatchDate { get; set; }
    public string? RouteName { get; set; }
    public string? DriverName { get; set; }
    public string? VehicleNumber { get; set; }
    public long? TransporterId { get; set; }
    public int TotalPackages { get; set; }
    public decimal TotalLoadValue { get; set; }
    public string Status { get; set; } = "Planned"; // Planned | InTransit | Completed

    public ICollection<LoadsheetInvoiceLink> Invoices { get; set; } = [];
}

public sealed class LoadsheetInvoiceLink : BaseEntity
{
    public long LoadsheetId { get; set; }
    public long SalesInvoiceId { get; set; }
    public int PackageCount { get; set; } = 1;
    public string? DeliveryRemarks { get; set; }

    public Loadsheet? Loadsheet { get; set; }
}

// ============================================================
// 2. PRODUCTION JOB CARDS, STAGES, PROCESS TYPES, GRADES & MATERIAL ISSUE
// ============================================================
public sealed class ProductionProcessType : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int SequenceOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ProductionGrade : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? QualityNotes { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ProductionStage : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int SequenceOrder { get; set; } = 1;
    public bool RequiresPreviousStage { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ProductionStatusMaster : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal CompletionPercent { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ProductionFieldLabel : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string FieldType { get; set; } = "Text"; // Text | Number | Select | Date
    public int SequenceOrder { get; set; } = 1;
    public string? OptionsCsv { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ProductionJobCard : BranchScopedEntity
{
    public string JobCardNumber { get; set; } = string.Empty;
    public DateOnly ScheduledDate { get; set; }
    public long BillOfMaterialId { get; set; }
    public long? ProcessTypeId { get; set; }
    public long? GradeId { get; set; }
    public decimal PlannedQuantity { get; set; }
    public decimal CompletedQuantity { get; set; }
    public decimal WastageQuantity { get; set; }
    public string StageName { get; set; } = "Queued"; // Queued | Cutting | Assembly | Finishing | QC | Completed
    public string Status { get; set; } = "Open"; // Open | InProgress | Completed | OnHold
    public string? AssignedWorkerName { get; set; }
    public string? Notes { get; set; }
}

public sealed class MaterialIssue : BranchScopedEntity
{
    public long DocumentTypeId { get; set; }
    public long FinancialYearId { get; set; }
    public string IssueNumber { get; set; } = string.Empty;
    public DateOnly IssueDate { get; set; }
    public long FromGodownId { get; set; }
    public long? JobCardId { get; set; }
    public string? IssuedToDepartment { get; set; }
    public decimal TotalCost { get; set; }
    public string? Remarks { get; set; }

    public ICollection<MaterialIssueLine> Lines { get; set; } = [];
}

public sealed class MaterialIssueLine : BaseEntity
{
    public long MaterialIssueId { get; set; }
    public long RawItemId { get; set; }
    public string? BatchNo { get; set; }
    public decimal IssuedQuantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal LineCost { get; set; }

    public MaterialIssue? MaterialIssue { get; set; }
}

// ============================================================
// 3. CUSTOMER / CATEGORY PRICE LISTS, MULTI-UOM & KIT BUNDLES
// ============================================================
public sealed class PriceList : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ScopeType { get; set; } = "General"; // General | Customer | Category
    public long? CustomerId { get; set; }
    public long? CategoryId { get; set; }
    public DateOnly? ValidFrom { get; set; }
    public DateOnly? ValidTo { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<PriceListItem> Items { get; set; } = [];
}

public sealed class PriceListItem : BaseEntity
{
    public long PriceListId { get; set; }
    public long ItemId { get; set; }
    public decimal MinimumQuantity { get; set; } = 1m;
    public decimal Rate { get; set; }
    public decimal DiscountPercent { get; set; }

    public PriceList? PriceList { get; set; }
}

public sealed class ItemUnitConversion : BaseEntity
{
    public long ItemId { get; set; }
    public long SecondaryUnitId { get; set; }
    public decimal ConversionFactorToBase { get; set; } = 1m; // e.g. 1 BOX = 12 NOS
    public decimal? OverrideSalesRate { get; set; }
    public string? SecondaryBarcode { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class KitBundle : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal BundleSalesRate { get; set; }
    public long? TaxMasterId { get; set; }
    public bool AutoDeductComponentsOnSale { get; set; } = true;
    public bool IsActive { get; set; } = true;

    public ICollection<KitBundleItem> Components { get; set; } = [];
}

public sealed class KitBundleItem : BaseEntity
{
    public long KitBundleId { get; set; }
    public long ComponentItemId { get; set; }
    public decimal QuantityPerKit { get; set; } = 1m;

    public KitBundle? KitBundle { get; set; }
}
