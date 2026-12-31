using Ofa.Domain.Enums;

namespace Ofa.Common.Tax;

public sealed record TaxLineInput
{
    public decimal Quantity { get; init; }
    public decimal UnitPrice { get; init; }
    public decimal DiscountAmount { get; init; }
    public decimal DiscountPercent { get; init; }
    public decimal Mrp { get; init; }
    public bool IsTaxInclusive { get; init; }
    public bool TaxOnMrp { get; init; }
    public string SellerStateCode { get; init; } = "32";
    public string BuyerStateCode { get; init; } = "32";
    public decimal GstPercent { get; init; }

    // Item-level Additional Cess
    public CessCalculationType AdditionalCessType { get; init; } = CessCalculationType.Percentage;
    public decimal AdditionalCessPercent { get; init; }
    public decimal AdditionalCessPerUnit { get; init; }

    // Special / Kerala Flood Cess (typically B2C unregistered)
    public decimal SpecialCessPercent { get; init; }

    // Cigarette Cess (CIGCESS): supports BOTH per-unit fixed and % simultaneously
    public decimal CigaretteCessPercent { get; init; }
    public decimal CigaretteCessPerUnit { get; init; }

    public int Precision { get; init; } = 2;
}

public sealed record TaxLineResult
{
    public bool IsInterState { get; init; }
    public decimal GrossBeforeDiscount { get; init; }
    public decimal DiscountAmount { get; init; }
    public decimal TaxableValue { get; init; }
    public decimal CgstPercent { get; init; }
    public decimal CgstAmount { get; init; }
    public decimal SgstPercent { get; init; }
    public decimal SgstAmount { get; init; }
    public decimal IgstPercent { get; init; }
    public decimal IgstAmount { get; init; }
    public decimal TotalGstAmount { get; init; }
    public decimal AdditionalCessAmount { get; init; }
    public decimal SpecialCessAmount { get; init; }
    public decimal CigaretteCessAmount { get; init; }
    public decimal TotalCessAmount { get; init; }
    public decimal LineTotal { get; init; }
}
