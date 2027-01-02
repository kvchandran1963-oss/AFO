using Ofa.Domain.Common;

namespace Ofa.Domain.Entities.Tenant;

public enum AccountNature
{
    Assets = 1,
    Liabilities = 2,
    Equity = 3,
    Income = 4,
    Expense = 5
}

public enum CashFlowCategory
{
    None = 0,
    Operating = 1,
    Investing = 2,
    Financing = 3,
    CashAndCashEquivalents = 4
}

public sealed class LedgerGroup : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public long? ParentGroupId { get; set; }
    public AccountNature Nature { get; set; } = AccountNature.Assets;

    /// <summary>
    /// True for Direct/Trading groups (Sales, Purchase, Direct Income/Expense) that compute Gross Profit.
    /// False for Indirect P&amp;L groups and Balance Sheet groups.
    /// </summary>
    public bool AffectsGrossProfit { get; set; }

    /// <summary>
    /// Enables Cash Flow Statement classification without re-tagging accounts in the future.
    /// </summary>
    public CashFlowCategory CashFlowCategory { get; set; } = CashFlowCategory.Operating;

    /// <summary>
    /// Materialized ancestor path (e.g. "/1/4/12/") for fast tree queries and arbitrary nesting depth.
    /// </summary>
    public string HierarchyPath { get; set; } = "/";
    public int Depth { get; set; }
    public int SortOrder { get; set; } = 100;
    public string? ScheduleCode { get; set; } // Optional Schedule-III / Statutory reporting code
    public bool IsSystemGroup { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class Ledger : BaseEntity
{
    public long LedgerGroupId { get; set; }
    public long? BranchId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Alias { get; set; }
    public decimal OpeningBalance { get; set; }
    public string OpeningBalanceType { get; set; } = "Dr"; // Dr | Cr
    public bool EnableBillByBillAgeing { get; set; }
    public int CreditDays { get; set; }
    public decimal CreditLimit { get; set; }
    public string? Gstin { get; set; }
    public string StateCode { get; set; } = "32";
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public bool IsSystemLedger { get; set; }
    public bool IsActive { get; set; } = true;

    public LedgerGroup? LedgerGroup { get; set; }
}

public sealed class CostCentre : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public long? BranchId { get; set; }
    public long? ParentCostCentreId { get; set; }
    public decimal AllocationPercent { get; set; } = 100m;
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class AnalyticsCentre : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? RegionalName { get; set; }
    public long? ParentAnalyticsId { get; set; }
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class Customer : BaseEntity
{
    public long LedgerId { get; set; }
    public long? BranchId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? RegionalName { get; set; }
    public string? ContactPerson { get; set; }
    public string? ContactNumber { get; set; }
    public string? Phone { get; set; }
    public string? WhatsAppNumber { get; set; }
    public string? Email { get; set; }
    public string? Gstin { get; set; }
    public string? Pan { get; set; }
    public string? Aadhaar { get; set; }
    public string StateCode { get; set; } = "32";
    public long? StateId { get; set; }
    public long? DistrictId { get; set; }
    public long? AreaId { get; set; }
    public long? RouteId { get; set; }
    public long? CustomerTypeId { get; set; }
    public long? AgentId { get; set; }
    public long? SalesmanId { get; set; }
    public long? PriceListId { get; set; }
    public long? CurrencyId { get; set; }
    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? City { get; set; }
    public string? PinCode { get; set; }
    public string? BankName { get; set; }
    public string? BankAccountNo { get; set; }
    public string? IfscCode { get; set; }
    public decimal OpeningBalance { get; set; }
    public string OpeningBalanceType { get; set; } = "Dr";
    public int CreditDays { get; set; }
    public decimal CreditLimit { get; set; }
    public string CreditDaysExceedAction { get; set; } = "Warning"; // Warning | Block
    public string CreditAmountExceedAction { get; set; } = "Warning"; // Warning | Block
    public int InvoiceCreditDays { get; set; }
    public decimal SingleInvoiceCreditLimit { get; set; }
    public int MaxOpenCreditBills { get; set; }
    public string? PriceTier { get; set; }
    public decimal TotalLoyaltyPoints { get; set; }
    public decimal RedeemedLoyaltyPoints { get; set; }
    public bool ListedInSupplier { get; set; }
    public string? Remarks { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class Supplier : BaseEntity
{
    public long LedgerId { get; set; }
    public long? BranchId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? RegionalName { get; set; }
    public string? ContactPerson { get; set; }
    public string? ContactNumber { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Gstin { get; set; }
    public string? Pan { get; set; }
    public string StateCode { get; set; } = "32";
    public long? StateId { get; set; }
    public long? DistrictId { get; set; }
    public long? AreaId { get; set; }
    public long? RouteId { get; set; }
    public long? AgentId { get; set; }
    public long? PriceListId { get; set; }
    public long? CurrencyId { get; set; }
    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? City { get; set; }
    public string? PinCode { get; set; }
    public string? BankName { get; set; }
    public string? BankAccountNo { get; set; }
    public string? IfscCode { get; set; }
    public decimal OpeningBalance { get; set; }
    public string OpeningBalanceType { get; set; } = "Cr";
    public int CreditDays { get; set; }
    public decimal CreditLimit { get; set; }
    public string CreditDaysExceedAction { get; set; } = "Warning"; // Warning | Block
    public string CreditAmountExceedAction { get; set; } = "Warning"; // Warning | Block
    public string? Remarks { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class Transporter : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? TransporterGstin { get; set; }
    public string? Pan { get; set; }
    public string? ContactPerson { get; set; }
    public string? Phone { get; set; }
    public string? AddressLine1 { get; set; }
    public string? VehicleNumber { get; set; }
    public int CreditDays { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ItemCategory : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? RegionalName { get; set; }
    public long? ParentCategoryId { get; set; }
    public long? ItemTypeId { get; set; }
    public long? DiscountGroupId { get; set; }
    public string? CategoryCodePrefix { get; set; }
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ItemType : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool TrackInventory { get; set; } = true;
    public string ProfileKind { get; set; } = "Standard"; // Standard | Medicine | Vehicle | Electronics | Grocery | Service
    public bool IsActive { get; set; } = true;
}

public sealed class UnitOfMeasure : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? RegionalName { get; set; }
    public string? UqcCode { get; set; } // GST UQC e.g. NOS, KGS, PCS
    public long? ParentUnitId { get; set; } // Compound unit parent e.g. 1 BOX = 12 NOS
    public decimal ConversionCount { get; set; } = 1m;
    public decimal BaseUnitCount { get; set; } = 1m; // Calculated multiplier down to root base unit
    public int DecimalPlaces { get; set; } = 2;
    public bool IsActive { get; set; } = true;
}

public sealed class Brand : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? RegionalName { get; set; }
    public string? Description { get; set; }
    public long? DefaultDiscountGroupId { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ItemDiscountGroup : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? RegionalName { get; set; }
    public decimal DiscountPercent { get; set; }
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ItemMaterialType : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? RegionalName { get; set; }
    public bool IsFinishedGood { get; set; } = true;
    public bool IsRawMaterial { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ItemSubCategory : BaseEntity
{
    public long CategoryId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? RegionalName { get; set; }
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ItemColour : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? HexCode { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ItemSize : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ItemDesign : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public sealed class ItemRack : BaseEntity
{
    public long? BranchId { get; set; }
    public long? GodownId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int RowsCount { get; set; } = 1;
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class Item : BranchScopedEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? RegionalName { get; set; }
    public string? Barcode { get; set; }
    public bool IsAutoBarcode { get; set; } = true;
    public string? PartNumber1 { get; set; }
    public string? PartNumber2 { get; set; }
    public string? MakeModel { get; set; }
    public long CategoryId { get; set; }
    public long? SubCategoryId { get; set; }
    public long? ItemTypeId { get; set; }
    public long? DiscountGroupId { get; set; }
    public long? MaterialTypeId { get; set; }
    public long? AnalyticsCentreId { get; set; }
    public long? BrandId { get; set; }
    public long? ColourId { get; set; }
    public long? SizeId { get; set; }
    public long? DesignId { get; set; }
    public long? RackId { get; set; }
    public int RackRowNumber { get; set; } = 1;
    public long? PreferredSupplierId { get; set; }
    public long BaseUnitId { get; set; }
    public long? SubUnit1Id { get; set; }
    public long? SubUnit2Id { get; set; }
    public decimal WeightInKg { get; set; }
    public string? HsnCode { get; set; }
    public long? TaxMasterId { get; set; }
    public long? CessMasterId { get; set; }
    public decimal CigaretteCessPerUnit { get; set; }
    public decimal CigaretteCessPercent { get; set; }
    public decimal PurchaseRate { get; set; }
    public decimal SalesRate { get; set; }
    public decimal WholesaleRate { get; set; }
    public decimal SpecialRate { get; set; }
    public decimal MinimumRate { get; set; }
    public decimal Mrp { get; set; }
    public decimal LandingCost { get; set; }
    public decimal OpeningStockQty { get; set; }
    public decimal OpeningStockRate { get; set; }
    public decimal CommissionPercent { get; set; }
    public bool TaxIncludedInSalesRate { get; set; }
    public bool TaxOnMrp { get; set; }
    public bool TrackBatch { get; set; }
    public bool TrackExpiry { get; set; }
    public bool IsBranchSyncEligible { get; set; } = true;
    public decimal ReorderLevel { get; set; }
    public decimal MinStockLevel { get; set; }
    public decimal MaxStockLevel { get; set; }
    public string? WarrantyPeriod { get; set; }
    public string? Description { get; set; }
    public string? ProfileAttributesJson { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Monotonic version stamped whenever this master record is created or updated for delta sync.
    /// </summary>
    public long SyncVersion { get; set; }
}

public sealed class ItemQuantityPriceSlab : BaseEntity
{
    public long ItemId { get; set; }
    public string SlabType { get; set; } = "Above"; // Above | Below | Between
    public decimal MinQuantity { get; set; }
    public decimal MaxQuantity { get; set; }
    public decimal Rate { get; set; }
    public decimal DiscountPercent { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ItemAlternateMapping : BaseEntity
{
    public long ItemId { get; set; }
    public long AlternateItemId { get; set; }
    public string MappingType { get; set; } = "Alternate"; // Alternate | Accessory
    public decimal Quantity { get; set; } = 1m;
    public decimal Rate { get; set; }
}

public sealed class ItemMedia : BaseEntity
{
    public long ItemId { get; set; }
    public string MediaKind { get; set; } = "Image"; // Image | Video | Url
    public string? Title { get; set; }
    public string UrlOrData { get; set; } = string.Empty;
}

public sealed class ItemFeatureValue : BaseEntity
{
    public long ItemId { get; set; }
    public string FeatureName { get; set; } = string.Empty;
    public string FeatureValue { get; set; } = string.Empty;
}

/// <summary>
/// Tracks per-entity master version counters so clients sync only incremental changes.
/// </summary>
public sealed class MasterSyncVersion : BaseEntity
{
    public string EntityName { get; set; } = string.Empty;
    public long CurrentVersion { get; set; } = 1;
}
