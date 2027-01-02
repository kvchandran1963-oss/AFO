using System.Text.Json;
using Ofa.Domain.Enums;

namespace Ofa.Application.Settings;

public sealed record PackagePreset(
    string Code,
    string Name,
    string Description,
    PackageKind Kind,
    decimal MonthlyPrice,
    decimal YearlyPrice,
    IReadOnlyList<string> ModuleKeys,
    IReadOnlyList<string> FeatureKeys,
    IReadOnlyDictionary<string, int> Limits,
    IReadOnlySet<string> AllowedSettingKeys,
    IReadOnlyDictionary<string, object?> InitialSettingValues);

/// <summary>
/// Authoritative SaaS package tiers (Essential -> Growth -> Pro -> Prime) controlling BOTH
/// menu/module availability AND per-screen setting allowlists/defaults without losing tenant data on upgrades.
/// </summary>
public static class PackageTierCatalogue
{
    public const string AllowPrefix = "setting.allow:";
    public const string DefaultPrefix = "setting.def:";

    private static readonly string[] EssentialAllowedSettings =
    [
        "ui.designPreset",
        "company.taxSystem.isGst",
        "company.taxSystem",
        "company.regionProfile",
        "company.language.secondary",
        "tax.zatcaQrEnabled",
        "company.stateCode",
        "company.currencyCode",
        "company.currencySymbol",
        "company.roundOffPrecision",
        "company.bankName",
        "company.bankAccountNo",
        "company.bankIfscCode",
        "company.termsAndConditions",
        "company.declaration",
        "inventory.autoBarcodeEnabled",
        "inventory.barcodePrefix",
        "inventory.barcodeNextSequence",
        "inventory.barcodeAutoIncrementQty",
        "inventory.brandEnabled",
        "sales.defaultPaymentMode",
        "sales.negativeStockAllowed",
        "sales.roundOffEnabled",
        "sales.posEnabled",
        "sales.lineDiscountEnabled",
        "sales.billDiscountEnabled",
        "purchase.landingCostAutoUpdate",
        "accounting.bankAccountingEnabled",
        "documents.selectMasterInVoucher",
        "documents.defaultPaperSize",
        "documents.paperOrientation",
        "documents.backgroundPrint",
        "documents.showItemCode",
        "tax.pricesIncludeTaxByDefault",
        "tax.multipleTaxSlabsEnabled",
        "sales.isCompositionDealer"
    ];

    private static readonly string[] GrowthExtras =
    [
        "inventory.godownEnabled",
        "inventory.batchTrackingEnabled",
        "inventory.categoryBatchEnabled",
        "inventory.batchBarcodeEnabled",
        "inventory.barcodeSettingsMode",
        "inventory.subCategoryEnabled",
        "inventory.itemTypeEnabled",
        "inventory.multiUnitEnabled",
        "inventory.multiPriceTiersEnabled",
        "inventory.qtyWisePricingEnabled",
        "inventory.itemTransferBillEnabled",
        "inventory.itemMinRateEnforced",
        "sales.salesOrdersEnabled",
        "sales.quotationsEnabled",
        "sales.tokensEnabled",
        "sales.freeQuantityEnabled",
        "sales.splitPaymentEnabled",
        "sales.adjustmentEnabled",
        "sales.globalDiscountEnabled",
        "sales.globalMrpEnabled",
        "sales.globalMrpMarginPercent",
        "sales.kitGroupEnabled",
        "billing.transportAndShippingEnabled",
        "billing.additionalLedgersEnabled",
        "purchase.freeQuantityEnabled",
        "purchase.autoRateCalculation",
        "purchase.autoRateAgainst",
        "accounting.billByBillAgeingEnabled",
        "accounting.ageingAdjustmentEnabled",
        "partners.bankDetailsEnabled",
        "documents.billTypesEnabled",
        "documents.resetNumbersPerFinancialYear",
        "documents.includeFyCodeInNumber",
        "documents.showItemDescription"
    ];

    private static readonly string[] ProExtras =
    [
        "inventory.advancedItemFieldsEnabled",
        "inventory.itemSizeEnabled",
        "inventory.itemColourEnabled",
        "inventory.itemDesignEnabled",
        "inventory.itemImagesEnabled",
        "inventory.itemAlternateEnabled",
        "inventory.makeModelEnabled",
        "inventory.itemRackEnabled",
        "inventory.itemSpecsEnabled",
        "inventory.categoryBarcodeEnabled",
        "sales.groupDiscountEnabled",
        "sales.sqftCalculationEnabled",
        "partners.territoryRoutingEnabled",
        "partners.creditControlEnabled",
        "partners.salesmanTrackingEnabled",
        "accounting.journalAndContraEnabled",
        "accounting.costCentreEnabled",
        "accounting.analyticsCentreEnabled",
        "documents.twoFactorPaymentApproval",
        "documents.showDefaultPurchaseRate",
        "fy.transitionMode",
        "fy.deferOpeningSync",
        "fy.includeOpeningBalancesOnSplit",
        "fy.includeOpeningStockOnSplit",
        "fy.lockPriorYearOnSync",
        "tax.cessEnabled",
        "tax.additionalItemCessEnabled",
        "tax.cigaretteCessEnabled",
        "tax.purchaseTaxOnMrp",
        "tax.salesTaxOnMrp",
        "tax.showTaxLedgerColumn",
        "tax.eInvoiceEnabled",
        "tax.eWayBillEnabled",
        "tax.eWayThresholdAmount"
    ];

    public static readonly IReadOnlyList<PackagePreset> StandardPlans;

    static PackageTierCatalogue()
    {
        var essentialSet = new HashSet<string>(EssentialAllowedSettings, StringComparer.OrdinalIgnoreCase);
        var growthSet = new HashSet<string>(essentialSet.Concat(GrowthExtras), StringComparer.OrdinalIgnoreCase);
        var proSet = new HashSet<string>(growthSet.Concat(ProExtras), StringComparer.OrdinalIgnoreCase);
        var primeSet = new HashSet<string>(SettingsCatalogue.All.Select(s => s.Key), StringComparer.OrdinalIgnoreCase);

        StandardPlans =
        [
            new PackagePreset(
                Code: "ESSENTIAL",
                Name: "Essential Retail Suite",
                Description: "Single-store clean POS, 1-page Item & Party screens, GST/Non-GST Invoices, Simple Purchase & Cash/Bank Vouchers.",
                Kind: PackageKind.BasePlan,
                MonthlyPrice: 499m,
                YearlyPrice: 4990m,
                ModuleKeys: ["general", "inventory", "billing", "accounting", "reports"],
                FeatureKeys: ["inventory.barcodes", "menu.pos", "tier.essential"],
                Limits: new Dictionary<string, int>
                {
                    ["maxBranches"] = 1,
                    ["maxGodowns"] = 1,
                    ["maxUsers"] = 2,
                    ["maxTerminals"] = 1
                },
                AllowedSettingKeys: essentialSet,
                InitialSettingValues: new Dictionary<string, object?>
                {
                    ["inventory.godownEnabled"] = false,
                    ["inventory.advancedItemFieldsEnabled"] = false,
                    ["inventory.multiPriceTiersEnabled"] = false,
                    ["inventory.qtyWisePricingEnabled"] = false,
                    ["inventory.itemSpecsEnabled"] = false,
                    ["inventory.batchTrackingEnabled"] = false,
                    ["inventory.multiUnitEnabled"] = false,
                    ["partners.territoryRoutingEnabled"] = false,
                    ["partners.creditControlEnabled"] = false,
                    ["partners.bankDetailsEnabled"] = false,
                    ["partners.salesmanTrackingEnabled"] = false,
                    ["partners.multiCurrencyEnabled"] = false,
                    ["billing.transportAndShippingEnabled"] = false,
                    ["billing.additionalLedgersEnabled"] = false,
                    ["sales.splitPaymentEnabled"] = false,
                    ["sales.salesOrdersEnabled"] = false,
                    ["sales.quotationsEnabled"] = false,
                    ["sales.tokensEnabled"] = false,
                    ["sales.posEnabled"] = true,
                    ["accounting.billByBillAgeingEnabled"] = false,
                    ["accounting.journalAndContraEnabled"] = false
                }),

            new PackagePreset(
                Code: "GROWTH",
                Name: "Commercial & Wholesale Suite",
                Description: "Multi-godown transfers, Batch & Expiry, Wholesale Price Tiers & Qty Slabs, Bill-by-Bill Ageing, Sales Orders, Quotations & 6-Floor Token POS.",
                Kind: PackageKind.BasePlan,
                MonthlyPrice: 1499m,
                YearlyPrice: 14990m,
                ModuleKeys: ["general", "inventory", "billing", "accounting", "reports", "gst"],
                FeatureKeys:
                [
                    "inventory.barcodes", "menu.pos", "menu.tokens", "menu.salesOrders",
                    "menu.quotations", "menu.transfers", "menu.ageing", "tier.growth"
                ],
                Limits: new Dictionary<string, int>
                {
                    ["maxBranches"] = 3,
                    ["maxGodowns"] = 10,
                    ["maxUsers"] = 10,
                    ["maxTerminals"] = 5
                },
                AllowedSettingKeys: growthSet,
                InitialSettingValues: new Dictionary<string, object?>
                {
                    ["inventory.godownEnabled"] = true,
                    ["inventory.batchTrackingEnabled"] = true,
                    ["inventory.multiPriceTiersEnabled"] = true,
                    ["inventory.qtyWisePricingEnabled"] = true,
                    ["inventory.advancedItemFieldsEnabled"] = false,
                    ["inventory.itemSpecsEnabled"] = false,
                    ["partners.territoryRoutingEnabled"] = false,
                    ["partners.creditControlEnabled"] = false,
                    ["partners.salesmanTrackingEnabled"] = false,
                    ["partners.multiCurrencyEnabled"] = false,
                    ["billing.transportAndShippingEnabled"] = true,
                    ["billing.additionalLedgersEnabled"] = true,
                    ["sales.splitPaymentEnabled"] = true,
                    ["sales.salesOrdersEnabled"] = true,
                    ["sales.quotationsEnabled"] = true,
                    ["sales.tokensEnabled"] = true,
                    ["accounting.billByBillAgeingEnabled"] = true,
                    ["accounting.journalAndContraEnabled"] = false
                }),

            new PackagePreset(
                Code: "PRO",
                Name: "Advanced Distribution & Retail Suite",
                Description: "Size/Colour/Design Variants, Credit Control, Territory Routing, Double-Entry Journals, Cost Centres, 2FA Approval, E-Way Bill & E-Invoice Compliance.",
                Kind: PackageKind.BasePlan,
                MonthlyPrice: 2999m,
                YearlyPrice: 29990m,
                ModuleKeys: ["general", "inventory", "billing", "accounting", "reports", "gst"],
                FeatureKeys:
                [
                    "inventory.barcodes", "gst.einvoice", "gst.eway", "gst.cigcess",
                    "menu.pos", "menu.tokens", "menu.salesOrders", "menu.quotations",
                    "menu.transfers", "menu.ageing", "menu.journal", "menu.brsProfit",
                    "menu.fySplit", "menu.territory", "menu.costCentres", "tier.pro"
                ],
                Limits: new Dictionary<string, int>
                {
                    ["maxBranches"] = 10,
                    ["maxGodowns"] = 50,
                    ["maxUsers"] = 30,
                    ["maxTerminals"] = 15
                },
                AllowedSettingKeys: proSet,
                InitialSettingValues: new Dictionary<string, object?>
                {
                    ["inventory.godownEnabled"] = true,
                    ["inventory.advancedItemFieldsEnabled"] = true,
                    ["inventory.multiPriceTiersEnabled"] = true,
                    ["inventory.qtyWisePricingEnabled"] = true,
                    ["inventory.itemSpecsEnabled"] = true,
                    ["partners.territoryRoutingEnabled"] = true,
                    ["partners.creditControlEnabled"] = true,
                    ["partners.bankDetailsEnabled"] = true,
                    ["partners.salesmanTrackingEnabled"] = true,
                    ["partners.multiCurrencyEnabled"] = false,
                    ["billing.transportAndShippingEnabled"] = true,
                    ["billing.additionalLedgersEnabled"] = true,
                    ["sales.splitPaymentEnabled"] = true,
                    ["sales.salesOrdersEnabled"] = true,
                    ["sales.quotationsEnabled"] = true,
                    ["sales.tokensEnabled"] = true,
                    ["accounting.billByBillAgeingEnabled"] = true,
                    ["accounting.journalAndContraEnabled"] = true,
                    ["accounting.costCentreEnabled"] = true
                }),

            new PackagePreset(
                Code: "PRIME",
                Name: "Prime Enterprise & Manufacturing Suite",
                Description: "Complete flagship ERP: Production/BOM & Job Cards, Multi-Branch Auto-Sync Replication, Multi-Currency, Branch-Scoped Series, E-Invoice & Full 9-Tab Masters.",
                Kind: PackageKind.BasePlan,
                MonthlyPrice: 4999m,
                YearlyPrice: 49990m,
                ModuleKeys: ["general", "inventory", "billing", "accounting", "reports", "gst", "production", "branchSync"],
                FeatureKeys:
                [
                    "inventory.barcodes", "gst.einvoice", "gst.eway", "gst.cigcess", "branchSync.rateScaling",
                    "menu.pos", "menu.tokens", "menu.salesOrders", "menu.quotations",
                    "menu.transfers", "menu.ageing", "menu.journal", "menu.brsProfit",
                    "menu.fySplit", "menu.territory", "menu.costCentres", "menu.production",
                    "menu.branchSync", "menu.printDesigner", "tier.prime"
                ],
                Limits: new Dictionary<string, int>
                {
                    ["maxBranches"] = 50,
                    ["maxGodowns"] = 200,
                    ["maxUsers"] = 200,
                    ["maxTerminals"] = 50
                },
                AllowedSettingKeys: primeSet,
                InitialSettingValues: new Dictionary<string, object?>
                {
                    ["inventory.godownEnabled"] = true,
                    ["inventory.advancedItemFieldsEnabled"] = true,
                    ["inventory.multiPriceTiersEnabled"] = true,
                    ["inventory.qtyWisePricingEnabled"] = true,
                    ["inventory.itemSpecsEnabled"] = true,
                    ["partners.territoryRoutingEnabled"] = true,
                    ["partners.creditControlEnabled"] = true,
                    ["partners.bankDetailsEnabled"] = true,
                    ["partners.salesmanTrackingEnabled"] = true,
                    ["partners.multiCurrencyEnabled"] = true,
                    ["billing.transportAndShippingEnabled"] = true,
                    ["billing.additionalLedgersEnabled"] = true,
                    ["sales.splitPaymentEnabled"] = true,
                    ["sales.salesOrdersEnabled"] = true,
                    ["sales.quotationsEnabled"] = true,
                    ["sales.tokensEnabled"] = true,
                    ["accounting.billByBillAgeingEnabled"] = true,
                    ["accounting.journalAndContraEnabled"] = true,
                    ["accounting.costCentreEnabled"] = true,
                    ["production.enabled"] = true,
                    ["branchSync.autoReplicationEnabled"] = true
                })
        ];
    }

    public static IReadOnlyList<string> BuildFeatureKeysWithSettings(PackagePreset preset)
    {
        var keys = new List<string>(preset.FeatureKeys);
        foreach (var k in preset.AllowedSettingKeys)
            keys.Add($"{AllowPrefix}{k}");

        foreach (var kv in preset.InitialSettingValues)
        {
            var raw = JsonSerializer.Serialize(kv.Value);
            if (raw.Length <= 80)
                keys.Add($"{DefaultPrefix}{kv.Key}={raw}");
        }

        return keys;
    }

    public static (HashSet<string>? AllowedKeys, Dictionary<string, object?> InitialValues) ExtractSettingsPolicyFromFeatures(
        IEnumerable<string> featureKeys,
        IReadOnlySet<string>? packageModules = null)
    {
        var list = featureKeys.ToList();
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var initials = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        var hasExplicitAllows = false;

        foreach (var fk in list)
        {
            if (fk.StartsWith(AllowPrefix, StringComparison.OrdinalIgnoreCase))
            {
                hasExplicitAllows = true;
                allowed.Add(fk[AllowPrefix.Length..]);
            }
            else if (fk.StartsWith(DefaultPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var body = fk[DefaultPrefix.Length..];
                var eqIdx = body.IndexOf('=');
                if (eqIdx > 0)
                {
                    var settingKey = body[..eqIdx];
                    var jsonVal = body[(eqIdx + 1)..];
                    if (SettingsCatalogue.ByKey.TryGetValue(settingKey, out var def))
                    {
                        initials[settingKey] = DeserializeTyped(jsonVal, def.DataType);
                    }
                }
            }
        }

        if (!hasExplicitAllows)
        {
            if (packageModules is null)
                return (null, initials);

            foreach (var def in SettingsCatalogue.All)
            {
                if (string.IsNullOrWhiteSpace(def.RequiredModule) || packageModules.Contains(def.RequiredModule))
                    allowed.Add(def.Key);
            }
        }

        return (allowed, initials);
    }

    private static object? DeserializeTyped(string json, SettingDataType type)
    {
        try
        {
            return type switch
            {
                SettingDataType.Bool => JsonSerializer.Deserialize<bool>(json),
                SettingDataType.Int => JsonSerializer.Deserialize<int>(json),
                SettingDataType.Decimal => JsonSerializer.Deserialize<decimal>(json),
                SettingDataType.Text or SettingDataType.Enum => JsonSerializer.Deserialize<string>(json),
                _ => JsonSerializer.Deserialize<object>(json)
            };
        }
        catch
        {
            return null;
        }
    }
}
