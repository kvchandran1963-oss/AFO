using Ofa.Domain.Enums;

namespace Ofa.Common.Tax;

/// <summary>
/// Authoritative, side-effect-free GST, Additional Cess, Special Cess, and Cigarette Cess calculator.
/// Eliminates legacy PHP inclusive-tax overwrite bugs and omitted CigCess totals.
/// </summary>
public static class TaxCalculator
{
    public static TaxLineResult CalculateLine(TaxLineInput input)
    {
        var precision = Math.Clamp(input.Precision, 0, 4);
        var qty = Math.Max(0m, input.Quantity);
        var unitPrice = Math.Max(0m, input.UnitPrice);

        var gross = qty * unitPrice;
        var discount = input.DiscountAmount > 0m
            ? Math.Min(gross, input.DiscountAmount)
            : Math.Round(gross * (Math.Clamp(input.DiscountPercent, 0m, 100m) / 100m), precision, MidpointRounding.AwayFromZero);

        var netAmount = Math.Max(0m, gross - discount);
        var isInterState = !string.Equals(
            input.SellerStateCode.Trim(),
            input.BuyerStateCode.Trim(),
            StringComparison.OrdinalIgnoreCase);

        var effectiveGst = Math.Max(0m, input.GstPercent);
        var effectiveAdditionalCessPct = input.AdditionalCessType is CessCalculationType.Percentage or CessCalculationType.PercentagePlusFixed
            ? Math.Max(0m, input.AdditionalCessPercent)
            : 0m;
        var effectiveSpecialCessPct = Math.Max(0m, input.SpecialCessPercent);
        var effectiveCigCessPct = Math.Max(0m, input.CigaretteCessPercent);

        var fixedAdditionalCess = input.AdditionalCessType is CessCalculationType.FixedPerUnit or CessCalculationType.PercentagePlusFixed
            ? Math.Round(qty * Math.Max(0m, input.AdditionalCessPerUnit), precision, MidpointRounding.AwayFromZero)
            : 0m;
        var fixedCigCess = Math.Round(qty * Math.Max(0m, input.CigaretteCessPerUnit), precision, MidpointRounding.AwayFromZero);

        decimal taxableValue;
        if (input.TaxOnMrp && input.Mrp > 0m)
        {
            var mrpTotal = qty * input.Mrp;
            var divisor = 1m + ((effectiveGst + effectiveAdditionalCessPct + effectiveSpecialCessPct) / 100m);
            taxableValue = Math.Round(mrpTotal / divisor, precision, MidpointRounding.AwayFromZero);
        }
        else if (input.IsTaxInclusive)
        {
            // Back-calculate taxable base from inclusive amount after subtracting fixed per-unit cesses
            var inclusiveExFixedCess = Math.Max(0m, netAmount - fixedAdditionalCess - fixedCigCess);
            var totalRatePct = effectiveGst + effectiveAdditionalCessPct + effectiveSpecialCessPct + effectiveCigCessPct;
            var divisor = 1m + (totalRatePct / 100m);
            taxableValue = divisor > 0m
                ? Math.Round(inclusiveExFixedCess / divisor, precision, MidpointRounding.AwayFromZero)
                : inclusiveExFixedCess;
        }
        else
        {
            taxableValue = Math.Round(netAmount, precision, MidpointRounding.AwayFromZero);
        }

        decimal cgstPct = 0m, sgstPct = 0m, igstPct = 0m;
        decimal cgstAmt = 0m, sgstAmt = 0m, igstAmt = 0m;

        if (isInterState)
        {
            igstPct = effectiveGst;
            igstAmt = Math.Round(taxableValue * (igstPct / 100m), precision, MidpointRounding.AwayFromZero);
        }
        else
        {
            cgstPct = effectiveGst / 2m;
            sgstPct = effectiveGst / 2m;
            cgstAmt = Math.Round(taxableValue * (cgstPct / 100m), precision, MidpointRounding.AwayFromZero);
            // Compute SGST symmetrically so CGST + SGST matches split rounding
            sgstAmt = Math.Round(taxableValue * (sgstPct / 100m), precision, MidpointRounding.AwayFromZero);
        }

        var totalGst = cgstAmt + sgstAmt + igstAmt;

        var pctAdditionalCess = Math.Round(taxableValue * (effectiveAdditionalCessPct / 100m), precision, MidpointRounding.AwayFromZero);
        var additionalCess = pctAdditionalCess + fixedAdditionalCess;

        var specialCess = Math.Round(taxableValue * (effectiveSpecialCessPct / 100m), precision, MidpointRounding.AwayFromZero);

        var pctCigCess = Math.Round(taxableValue * (effectiveCigCessPct / 100m), precision, MidpointRounding.AwayFromZero);
        var cigCess = pctCigCess + fixedCigCess;

        var totalCess = additionalCess + specialCess + cigCess;
        var lineTotal = input.IsTaxInclusive && !input.TaxOnMrp
            ? Math.Round(netAmount, precision, MidpointRounding.AwayFromZero)
            : Math.Round(taxableValue + totalGst + totalCess, precision, MidpointRounding.AwayFromZero);

        // Guarantee exact algebraic identity: TaxableValue + TotalGstAmount + TotalCessAmount == LineTotal
        if (input.IsTaxInclusive && !input.TaxOnMrp)
        {
            taxableValue = Math.Round(lineTotal - totalGst - totalCess, precision, MidpointRounding.AwayFromZero);
        }

        return new TaxLineResult
        {
            IsInterState = isInterState,
            GrossBeforeDiscount = Math.Round(gross, precision, MidpointRounding.AwayFromZero),
            DiscountAmount = Math.Round(discount, precision, MidpointRounding.AwayFromZero),
            TaxableValue = taxableValue,
            CgstPercent = cgstPct,
            CgstAmount = cgstAmt,
            SgstPercent = sgstPct,
            SgstAmount = sgstAmt,
            IgstPercent = igstPct,
            IgstAmount = igstAmt,
            TotalGstAmount = totalGst,
            AdditionalCessAmount = additionalCess,
            SpecialCessAmount = specialCess,
            CigaretteCessAmount = cigCess,
            TotalCessAmount = totalCess,
            LineTotal = lineTotal
        };
    }
}
