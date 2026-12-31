namespace Ofa.Common.Tax;

/// <summary>
/// Single authoritative calculation pipeline used by Sales, Sales Orders, Purchases, Returns,
/// 6-Floor Supermarket Tokens, and live API/UI calculation previews.
/// Evaluates every active tenant setting deterministically before computing GST/Cess, Landing Cost, and Round-Off.
/// </summary>
public static class DocumentCalculationEngine
{
    public static DocumentCalculationResult Calculate(DocumentCalculationRequest request)
    {
        var s = request.Settings ?? CalculationSettingsSnapshot.Default;
        var precision = Math.Clamp(s.Precision, 0, 4);
        var warnings = new List<string>();

        if (request.Lines.Count == 0)
        {
            return new DocumentCalculationResult();
        }

        // Phase 1: Normalize quantities (SqFt), rates (Global MRP / MinRate guard), stock guard, and line-level discounts
        var staged = new List<(DocumentLineCalculationInput Input, decimal Qty, decimal FreeQty, decimal Rate, decimal Gross, decimal LineDiscPct, decimal LineDiscAmt, decimal PreBillNet)>(request.Lines.Count);

        var applyGlobalLineDiscount = s.GlobalDiscountEnabled && request.GlobalDiscountPercent > 0m;

        foreach (var line in request.Lines)
        {
            var effectiveQty = s.SqftCalculationEnabled && line.Length > 0m && line.Width > 0m
                ? Math.Round(line.Length * line.Width * Math.Max(1m, line.PieceCount), 3, MidpointRounding.AwayFromZero)
                : Math.Max(0m, line.Quantity);

            decimal effectiveFreeQty;
            if (s.FreeQuantityEnabled)
            {
                effectiveFreeQty = Math.Max(0m, line.FreeQuantity);
            }
            else
            {
                if (line.FreeQuantity > 0m)
                    warnings.Add($"Free quantity on item #{line.ItemId} ignored because Free Quantity setting is OFF.");
                effectiveFreeQty = 0m;
            }

            var effectiveRate = Math.Max(0m, line.UnitPrice);
            if (request.DocumentKind != CalculationDocumentKind.Purchase
                && s.GlobalMrpEnabled
                && effectiveRate == 0m
                && line.Mrp > 0m)
            {
                var margin = Math.Clamp(s.GlobalMrpMarginPercent, 0m, 100m);
                effectiveRate = Math.Round(line.Mrp * (1m - (margin / 100m)), precision, MidpointRounding.AwayFromZero);
            }

            // Min-Rate Guard on outward Sales / Orders
            if (request.DocumentKind != CalculationDocumentKind.Purchase
                && !request.IsReturn
                && s.EnforceMinRate
                && line.MinSalesRate > 0m
                && effectiveRate < line.MinSalesRate)
            {
                var msg = $"Selling rate ({effectiveRate:0.00}) for {line.ItemName ?? $"Item #{line.ItemId}"} cannot be below minimum rate ({line.MinSalesRate:0.00}).";
                if (request.StrictValidation)
                    throw new InvalidOperationException(msg);
                warnings.Add(msg);
            }

            // Negative-Stock Guard on outward Sales
            if (request.DocumentKind == CalculationDocumentKind.Sales
                && !request.IsReturn
                && !s.NegativeStockAllowed
                && line.AvailableStock.HasValue
                && (effectiveQty + effectiveFreeQty) > line.AvailableStock.Value)
            {
                var msg = $"Insufficient stock for {line.ItemName ?? $"Item #{line.ItemId}"}: available {line.AvailableStock.Value:0.###}, requested {effectiveQty + effectiveFreeQty:0.###}.";
                if (request.StrictValidation)
                    throw new InvalidOperationException(msg);
                warnings.Add(msg);
            }

            var gross = Math.Round(effectiveQty * effectiveRate, precision, MidpointRounding.AwayFromZero);

            decimal discPct;
            decimal discAmt;
            if (applyGlobalLineDiscount)
            {
                discPct = Math.Clamp(request.GlobalDiscountPercent, 0m, 100m);
                discAmt = Math.Round(gross * (discPct / 100m), precision, MidpointRounding.AwayFromZero);
            }
            else if (line.DiscountAmount > 0m)
            {
                discAmt = Math.Min(gross, Math.Round(line.DiscountAmount, precision, MidpointRounding.AwayFromZero));
                discPct = gross > 0m ? Math.Round((discAmt / gross) * 100m, 4, MidpointRounding.AwayFromZero) : 0m;
            }
            else
            {
                var rawPct = line.DiscountPercent > 0m
                    ? line.DiscountPercent
                    : (s.GroupDiscountEnabled ? line.GroupDiscountPercent : 0m);
                discPct = Math.Clamp(rawPct, 0m, 100m);
                discAmt = Math.Round(gross * (discPct / 100m), precision, MidpointRounding.AwayFromZero);
            }

            var preBillNet = Math.Max(0m, gross - discAmt);
            staged.Add((line, effectiveQty, effectiveFreeQty, effectiveRate, gross, discPct, discAmt, preBillNet));
        }

        // Phase 2: Mutual-Exclusion Bill-Level Discount (skipped automatically when Global Line Discount is active)
        var totalPreBillNet = staged.Sum(x => x.PreBillNet);
        var requestedBillDiscount = 0m;
        if (s.BillDiscountEnabled && !applyGlobalLineDiscount && totalPreBillNet > 0m)
        {
            if (request.BillDiscountAmount > 0m)
                requestedBillDiscount = Math.Min(totalPreBillNet, Math.Round(request.BillDiscountAmount, precision, MidpointRounding.AwayFromZero));
            else if (request.BillDiscountPercent > 0m)
                requestedBillDiscount = Math.Round(totalPreBillNet * (Math.Clamp(request.BillDiscountPercent, 0m, 100m) / 100m), precision, MidpointRounding.AwayFromZero);
        }

        // Allocate bill discount proportionally across lines so GST is calculated on post-discount net value
        var billAllocations = AllocateProportional(staged.Select(x => x.PreBillNet).ToList(), requestedBillDiscount, precision);

        // Phase 3: Line GST & Cess via authoritative TaxCalculator
        var taxActive = s.IsGstEnabled
            && !string.Equals(s.TaxSystem, "NONE", StringComparison.OrdinalIgnoreCase)
            && !s.IsCompositionDealer;

        var interimLines = new List<(DocumentLineCalculationInput Input, decimal Qty, decimal FreeQty, decimal Rate, decimal Gross, decimal DiscPct, decimal LineDiscAmt, decimal BillDiscAmt, decimal EffectiveGstPct, TaxLineResult Tax)>(staged.Count);

        for (var i = 0; i < staged.Count; i++)
        {
            var row = staged[i];
            var billDisc = billAllocations[i];
            var totalLineDiscount = row.LineDiscAmt + billDisc;

            var effectiveGstPct = taxActive
                ? (s.MultipleTaxSlabsEnabled ? Math.Max(0m, row.Input.GstPercent) : Math.Max(0m, request.DefaultTaxPercent > 0m ? request.DefaultTaxPercent : row.Input.GstPercent))
                : 0m;

            var isInclusive = row.Input.IsTaxInclusiveOverride ?? s.PricesIncludeTaxByDefault;
            var taxOnMrp = request.DocumentKind == CalculationDocumentKind.Purchase
                ? (row.Input.TaxOnMrpOverride ?? s.PurchaseTaxOnMrp)
                : (row.Input.TaxOnMrpOverride ?? s.SalesTaxOnMrp);

            var allowAdditionalCess = taxActive && (s.CessEnabled || s.AdditionalItemCessEnabled);
            var allowSpecialCess = taxActive && s.CessEnabled;
            var allowCigCess = taxActive && s.CigaretteCessEnabled;

            var taxResult = TaxCalculator.CalculateLine(new TaxLineInput
            {
                Quantity = row.Qty,
                UnitPrice = row.Rate,
                DiscountAmount = totalLineDiscount,
                Mrp = row.Input.Mrp,
                IsTaxInclusive = isInclusive,
                TaxOnMrp = taxOnMrp,
                SellerStateCode = request.SellerStateCode,
                BuyerStateCode = request.BuyerStateCode,
                GstPercent = effectiveGstPct,
                AdditionalCessType = row.Input.AdditionalCessType,
                AdditionalCessPercent = allowAdditionalCess ? row.Input.AdditionalCessPercent : 0m,
                AdditionalCessPerUnit = allowAdditionalCess ? row.Input.AdditionalCessPerUnit : 0m,
                SpecialCessPercent = allowSpecialCess ? row.Input.SpecialCessPercent : 0m,
                CigaretteCessPercent = allowCigCess ? row.Input.CigaretteCessPercent : 0m,
                CigaretteCessPerUnit = allowCigCess ? row.Input.CigaretteCessPerUnit : 0m,
                Precision = precision
            });

            interimLines.Add((row.Input, row.Qty, row.FreeQty, row.Rate, row.Gross, row.LineDiscPct, row.LineDiscAmt, billDisc, effectiveGstPct, taxResult));
        }

        // Phase 4: Landing Cost & Purchase Auto-Rate Calculation
        var otherCharges = Math.Round(request.OtherCharges, precision, MidpointRounding.AwayFromZero);
        var freightAllocations = request.DocumentKind == CalculationDocumentKind.Purchase && s.LandingCostAutoUpdate && otherCharges > 0m
            ? AllocateProportional(interimLines.Select(x => x.Tax.TaxableValue).ToList(), otherCharges, precision)
            : new decimal[interimLines.Count];

        var finalLines = new List<DocumentLineCalculationResult>(interimLines.Count);
        for (var i = 0; i < interimLines.Count; i++)
        {
            var r = interimLines[i];
            var totalReceivedUnits = r.Qty + r.FreeQty;
            var allocatedFreight = freightAllocations[i];
            var landingCostPerUnit = totalReceivedUnits > 0m
                ? Math.Round((r.Tax.TaxableValue + allocatedFreight) / totalReceivedUnits, Math.Max(2, precision), MidpointRounding.AwayFromZero)
                : r.Rate;

            var suggestedSalesRate = r.Input.RequestedSalesRate;
            if (request.DocumentKind == CalculationDocumentKind.Purchase
                && !request.IsReturn
                && s.AutoRateCalculation
                && suggestedSalesRate <= 0m)
            {
                var margin = Math.Max(0m, r.Input.MarginPercent);
                if (string.Equals(s.AutoRateAgainst, "MRP", StringComparison.OrdinalIgnoreCase) && r.Input.Mrp > 0m)
                {
                    suggestedSalesRate = Math.Round(r.Input.Mrp * (1m - (margin / 100m)), precision, MidpointRounding.AwayFromZero);
                }
                else
                {
                    suggestedSalesRate = Math.Round(landingCostPerUnit * (1m + (margin / 100m)), precision, MidpointRounding.AwayFromZero);
                }
            }

            finalLines.Add(new DocumentLineCalculationResult
            {
                ItemId = r.Input.ItemId,
                EffectiveQuantity = r.Qty,
                EffectiveFreeQuantity = r.FreeQty,
                EffectiveUnitPrice = r.Rate,
                GrossBeforeDiscount = r.Tax.GrossBeforeDiscount,
                LineDiscountPercent = r.DiscPct,
                LineDiscountAmount = r.LineDiscAmt,
                AllocatedBillDiscountAmount = r.BillDiscAmt,
                TotalDiscountAmount = r.Tax.DiscountAmount,
                TaxableValue = r.Tax.TaxableValue,
                GstPercent = r.EffectiveGstPct,
                IsInterState = r.Tax.IsInterState,
                CgstAmount = r.Tax.CgstAmount,
                SgstAmount = r.Tax.SgstAmount,
                IgstAmount = r.Tax.IgstAmount,
                AdditionalCessAmount = r.Tax.AdditionalCessAmount,
                SpecialCessAmount = r.Tax.SpecialCessAmount,
                CigaretteCessAmount = r.Tax.CigaretteCessAmount,
                TotalCessAmount = r.Tax.TotalCessAmount,
                LineTotal = r.Tax.LineTotal,
                AllocatedFreightAmount = allocatedFreight,
                LandingCostPerUnit = landingCostPerUnit,
                SuggestedSalesRate = suggestedSalesRate
            });
        }

        // Phase 5: Document Totals, Adjustment & Auto Round-Off
        var adjustment = s.AdjustmentEnabled
            ? Math.Round(request.AdjustmentAmount, precision, MidpointRounding.AwayFromZero)
            : 0m;

        var rawTotal = finalLines.Sum(x => x.LineTotal) + otherCharges + adjustment;

        decimal roundOff;
        if (request.ExplicitRoundOff.HasValue && request.ExplicitRoundOff.Value != 0m)
        {
            roundOff = Math.Round(request.ExplicitRoundOff.Value, precision, MidpointRounding.AwayFromZero);
        }
        else if (s.RoundOffEnabled)
        {
            var nearestWhole = Math.Round(rawTotal, 0, MidpointRounding.AwayFromZero);
            roundOff = Math.Round(nearestWhole - rawTotal, precision, MidpointRounding.AwayFromZero);
        }
        else
        {
            roundOff = 0m;
        }

        var grandTotal = Math.Round(rawTotal + roundOff, precision, MidpointRounding.AwayFromZero);

        return new DocumentCalculationResult
        {
            Lines = finalLines,
            Warnings = warnings,
            GrossTotal = finalLines.Sum(x => x.GrossBeforeDiscount),
            DiscountTotal = finalLines.Sum(x => x.TotalDiscountAmount),
            BillDiscountTotal = finalLines.Sum(x => x.AllocatedBillDiscountAmount),
            TaxableTotal = finalLines.Sum(x => x.TaxableValue),
            CgstTotal = finalLines.Sum(x => x.CgstAmount),
            SgstTotal = finalLines.Sum(x => x.SgstAmount),
            IgstTotal = finalLines.Sum(x => x.IgstAmount),
            CessTotal = finalLines.Sum(x => x.AdditionalCessAmount + x.SpecialCessAmount),
            CigaretteCessTotal = finalLines.Sum(x => x.CigaretteCessAmount),
            OtherCharges = otherCharges,
            AdjustmentAmount = adjustment,
            RoundOff = roundOff,
            GrandTotal = grandTotal
        };
    }

    private static decimal[] AllocateProportional(IReadOnlyList<decimal> weights, decimal totalToAllocate, int precision)
    {
        var result = new decimal[weights.Count];
        if (weights.Count == 0 || totalToAllocate == 0m) return result;

        var sumWeights = weights.Sum();
        if (sumWeights <= 0m) return result;

        var allocatedSoFar = 0m;
        for (var i = 0; i < weights.Count; i++)
        {
            if (i == weights.Count - 1)
            {
                result[i] = Math.Round(totalToAllocate - allocatedSoFar, precision, MidpointRounding.AwayFromZero);
            }
            else
            {
                var share = Math.Round(totalToAllocate * (weights[i] / sumWeights), precision, MidpointRounding.AwayFromZero);
                result[i] = share;
                allocatedSoFar += share;
            }
        }

        return result;
    }
}
