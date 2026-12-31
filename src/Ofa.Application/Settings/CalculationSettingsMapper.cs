using Ofa.Application.DTOs;
using Ofa.Common.Tax;

namespace Ofa.Application.Settings;

public static class CalculationSettingsMapper
{
    public static CalculationSettingsSnapshot FromResolved(ResolvedSettingsResponse response, CalculationDocumentKind kind = CalculationDocumentKind.Sales)
    {
        var map = response.Settings.ToDictionary(s => s.Key, s => s.Value, StringComparer.OrdinalIgnoreCase);

        bool GetBool(string key, bool fallback) =>
            map.TryGetValue(key, out var val) && val is bool b ? b : fallback;

        decimal GetDecimal(string key, decimal fallback)
        {
            if (!map.TryGetValue(key, out var val) || val is null) return fallback;
            return val switch
            {
                decimal d => d,
                int i => i,
                long l => l,
                double db => (decimal)db,
                _ => decimal.TryParse(val.ToString(), out var parsed) ? parsed : fallback
            };
        }

        int GetInt(string key, int fallback)
        {
            if (!map.TryGetValue(key, out var val) || val is null) return fallback;
            return val switch
            {
                int i => i,
                long l => (int)l,
                decimal d => (int)d,
                _ => int.TryParse(val.ToString(), out var parsed) ? parsed : fallback
            };
        }

        string GetString(string key, string fallback) =>
            map.TryGetValue(key, out var val) && val is string str && !string.IsNullOrWhiteSpace(str) ? str : fallback;

        var freeQtyKey = kind == CalculationDocumentKind.Purchase ? "purchase.freeQuantityEnabled" : "sales.freeQuantityEnabled";

        return new CalculationSettingsSnapshot
        {
            IsGstEnabled = GetBool("company.taxSystem.isGst", true),
            TaxSystem = GetString("company.taxSystem", "GST"),
            Precision = GetInt("company.roundOffPrecision", 2),
            IsCompositionDealer = GetBool("sales.isCompositionDealer", false),
            PricesIncludeTaxByDefault = GetBool("tax.pricesIncludeTaxByDefault", false),
            MultipleTaxSlabsEnabled = GetBool("tax.multipleTaxSlabsEnabled", true),
            CessEnabled = GetBool("tax.cessEnabled", false),
            AdditionalItemCessEnabled = GetBool("tax.additionalItemCessEnabled", false),
            CigaretteCessEnabled = GetBool("tax.cigaretteCessEnabled", false),
            SalesTaxOnMrp = GetBool("tax.salesTaxOnMrp", false),
            PurchaseTaxOnMrp = GetBool("tax.purchaseTaxOnMrp", false),
            SqftCalculationEnabled = GetBool("sales.sqftCalculationEnabled", false),
            GlobalMrpEnabled = GetBool("sales.globalMrpEnabled", false),
            GlobalMrpMarginPercent = GetDecimal("sales.globalMrpMarginPercent", 0m),
            GlobalDiscountEnabled = GetBool("sales.globalDiscountEnabled", false),
            BillDiscountEnabled = GetBool("sales.billDiscountEnabled", false),
            GroupDiscountEnabled = GetBool("sales.groupDiscountEnabled", false),
            FreeQuantityEnabled = GetBool(freeQtyKey, false),
            RoundOffEnabled = GetBool("sales.roundOffEnabled", true),
            AdjustmentEnabled = GetBool("sales.adjustmentEnabled", false),
            EnforceMinRate = GetBool("inventory.itemMinRateEnforced", true),
            NegativeStockAllowed = GetBool("sales.negativeStockAllowed", true),
            AutoRateCalculation = GetBool("purchase.autoRateCalculation", false),
            AutoRateAgainst = GetString("purchase.autoRateAgainst", "COST"),
            LandingCostAutoUpdate = GetBool("purchase.landingCostAutoUpdate", true)
        };
    }
}
