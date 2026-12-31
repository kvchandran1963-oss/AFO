using Ofa.Domain.Enums;

namespace Ofa.Common.Tax;

public enum CalculationDocumentKind
{
    Sales = 1,
    SalesOrder = 2,
    Purchase = 3
}

/// <summary>
/// Authoritative snapshot of all company/branch settings affecting calculation & transaction guards.
/// Built from ISettingsService on the server and mirrored by TransactionCalculatorService on the client.
/// </summary>
public sealed record CalculationSettingsSnapshot
{
    public static readonly CalculationSettingsSnapshot Default = new();

    public bool IsGstEnabled { get; init; } = true;
    public string TaxSystem { get; init; } = "GST";
    public int Precision { get; init; } = 2;

    public bool IsCompositionDealer { get; init; }
    public bool PricesIncludeTaxByDefault { get; init; }
    public bool MultipleTaxSlabsEnabled { get; init; } = true;
    public bool CessEnabled { get; init; }
    public bool AdditionalItemCessEnabled { get; init; }
    public bool CigaretteCessEnabled { get; init; }
    public bool SalesTaxOnMrp { get; init; }
    public bool PurchaseTaxOnMrp { get; init; }

    public bool SqftCalculationEnabled { get; init; }
    public bool GlobalMrpEnabled { get; init; }
    public decimal GlobalMrpMarginPercent { get; init; }
    public bool GlobalDiscountEnabled { get; init; }
    public bool BillDiscountEnabled { get; init; }
    public bool GroupDiscountEnabled { get; init; }
    public bool FreeQuantityEnabled { get; init; }
    public bool RoundOffEnabled { get; init; } = true;
    public bool AdjustmentEnabled { get; init; }

    public bool EnforceMinRate { get; init; } = true;
    public bool NegativeStockAllowed { get; init; } = true;

    public bool AutoRateCalculation { get; init; }
    public string AutoRateAgainst { get; init; } = "COST"; // COST | MRP
    public bool LandingCostAutoUpdate { get; init; } = true;
}

public sealed record DocumentLineCalculationInput
{
    public long ItemId { get; init; }
    public string? ItemName { get; init; }
    public decimal Quantity { get; init; }
    public decimal FreeQuantity { get; init; }
    public decimal Length { get; init; }
    public decimal Width { get; init; }
    public decimal PieceCount { get; init; } = 1m;
    public decimal UnitPrice { get; init; }
    public decimal Mrp { get; init; }
    public decimal MinSalesRate { get; init; }
    public decimal RequestedSalesRate { get; init; }
    public decimal MarginPercent { get; init; }
    public decimal DiscountPercent { get; init; }
    public decimal DiscountAmount { get; init; }
    public decimal GroupDiscountPercent { get; init; }
    public bool? IsTaxInclusiveOverride { get; init; }
    public bool? TaxOnMrpOverride { get; init; }
    public decimal GstPercent { get; init; }
    public CessCalculationType AdditionalCessType { get; init; } = CessCalculationType.Percentage;
    public decimal AdditionalCessPercent { get; init; }
    public decimal AdditionalCessPerUnit { get; init; }
    public decimal SpecialCessPercent { get; init; }
    public decimal CigaretteCessPercent { get; init; }
    public decimal CigaretteCessPerUnit { get; init; }
    public decimal? AvailableStock { get; init; }
}

public sealed record DocumentCalculationRequest
{
    public CalculationDocumentKind DocumentKind { get; init; } = CalculationDocumentKind.Sales;
    public bool IsReturn { get; init; }
    public string SellerStateCode { get; init; } = "32";
    public string BuyerStateCode { get; init; } = "32";
    public decimal GlobalDiscountPercent { get; init; }
    public decimal BillDiscountPercent { get; init; }
    public decimal BillDiscountAmount { get; init; }
    public decimal OtherCharges { get; init; }
    public decimal AdjustmentAmount { get; init; }
    public decimal? ExplicitRoundOff { get; init; }
    public decimal DefaultTaxPercent { get; init; }
    public bool StrictValidation { get; init; }
    public CalculationSettingsSnapshot Settings { get; init; } = CalculationSettingsSnapshot.Default;
    public IReadOnlyList<DocumentLineCalculationInput> Lines { get; init; } = [];
}

public sealed record DocumentLineCalculationResult
{
    public long ItemId { get; init; }
    public decimal EffectiveQuantity { get; init; }
    public decimal EffectiveFreeQuantity { get; init; }
    public decimal EffectiveUnitPrice { get; init; }
    public decimal GrossBeforeDiscount { get; init; }
    public decimal LineDiscountPercent { get; init; }
    public decimal LineDiscountAmount { get; init; }
    public decimal AllocatedBillDiscountAmount { get; init; }
    public decimal TotalDiscountAmount { get; init; }
    public decimal TaxableValue { get; init; }
    public decimal GstPercent { get; init; }
    public bool IsInterState { get; init; }
    public decimal CgstAmount { get; init; }
    public decimal SgstAmount { get; init; }
    public decimal IgstAmount { get; init; }
    public decimal AdditionalCessAmount { get; init; }
    public decimal SpecialCessAmount { get; init; }
    public decimal CigaretteCessAmount { get; init; }
    public decimal TotalCessAmount { get; init; }
    public decimal LineTotal { get; init; }
    public decimal AllocatedFreightAmount { get; init; }
    public decimal LandingCostPerUnit { get; init; }
    public decimal SuggestedSalesRate { get; init; }
}

public sealed record DocumentCalculationResult
{
    public IReadOnlyList<DocumentLineCalculationResult> Lines { get; init; } = [];
    public IReadOnlyList<string> Warnings { get; init; } = [];
    public decimal GrossTotal { get; init; }
    public decimal DiscountTotal { get; init; }
    public decimal BillDiscountTotal { get; init; }
    public decimal TaxableTotal { get; init; }
    public decimal CgstTotal { get; init; }
    public decimal SgstTotal { get; init; }
    public decimal IgstTotal { get; init; }
    public decimal CessTotal { get; init; }
    public decimal CigaretteCessTotal { get; init; }
    public decimal OtherCharges { get; init; }
    public decimal AdjustmentAmount { get; init; }
    public decimal RoundOff { get; init; }
    public decimal GrandTotal { get; init; }
}
