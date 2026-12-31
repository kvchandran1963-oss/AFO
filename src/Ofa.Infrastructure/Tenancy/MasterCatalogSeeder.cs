using Microsoft.EntityFrameworkCore;
using Ofa.Application.Settings;
using Ofa.Domain.Entities.Master;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Tenancy;

/// <summary>
/// Idempotently seeds Master Catalog modules, menus, and all 4 commercial SaaS Packages
/// (ESSENTIAL -> GROWTH -> PRO -> PRIME) on startup without overwriting custom admin edits.
/// </summary>
public static class MasterCatalogSeeder
{
    public static async Task SeedAsync(MasterDbContext masterDb, CancellationToken ct = default)
    {
        var defaultModules = new List<AppModule>
        {
            new() { Key = "accounting", Name = "Accounting & Finance", Description = "Ledgers, Vouchers, Ageing & Statements", SortOrder = 1 },
            new() { Key = "inventory", Name = "Inventory & Barcodes", Description = "Items, Multi-Godown, Batches & Barcodes", SortOrder = 2 },
            new() { Key = "production", Name = "Production & BOM", Description = "BOM Recipes, Manufacturing & Wastage", SortOrder = 3 },
            new() { Key = "billing", Name = "Sales, POS & Purchasing", Description = "Invoices, POS, Orders, Quotes & Purchases", SortOrder = 4 },
            new() { Key = "gst", Name = "GST, E-Way & E-Invoice", Description = "Tax Returns, E-Way Bill & NIC E-Invoice", SortOrder = 5 },
            new() { Key = "branchSync", Name = "Multi-Branch Auto Sync", Description = "Cross-Branch Rule Replication", SortOrder = 6 },
            new() { Key = "reports", Name = "Financial & Profit Reports", Description = "Trial Balance, P&L, BRS & Item Profit", SortOrder = 7 },
            new() { Key = "general", Name = "Company, Settings & Access", Description = "Partners, Series, Prints & Settings", SortOrder = 8 }
        };

        var existingModKeys = (await masterDb.AppModules.Select(m => m.Key).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var addedMods = defaultModules.Where(m => !existingModKeys.Contains(m.Key)).ToList();
        if (addedMods.Count > 0)
        {
            masterDb.AppModules.AddRange(addedMods);
            await masterDb.SaveChangesAsync(ct);
        }

        var modByKey = (await masterDb.AppModules.ToListAsync(ct))
            .ToDictionary(m => m.Key, StringComparer.OrdinalIgnoreCase);

        var desiredMenus = new List<AppMenu>
        {
            new() { AppModuleId = modByKey["accounting"].Id, Key = "acc.ledgers", Title = "Ledgers & Groups", RoutePath = "/acc/ledgers", Icon = "fa-book", SortOrder = 1 },
            new() { AppModuleId = modByKey["accounting"].Id, Key = "acc.vouchers", Title = "Vouchers", RoutePath = "/acc/vouchers", Icon = "fa-receipt", SortOrder = 2 },
            new() { AppModuleId = modByKey["accounting"].Id, Key = "acc.ageing", Title = "Bill-by-Bill Ageing", RoutePath = "/acc/ageing", Icon = "fa-hourglass-half", SortOrder = 3 },
            new() { AppModuleId = modByKey["reports"].Id, Key = "acc.reports", Title = "Trial Bal / P&L / BS", RoutePath = "/acc/reports", Icon = "fa-scale-balanced", SortOrder = 1 },
            new() { AppModuleId = modByKey["reports"].Id, Key = "acc.brsProfit", Title = "BRS & Item Profit", RoutePath = "/acc/brs-profit", Icon = "fa-magnifying-glass-chart", SortOrder = 2 },
            new() { AppModuleId = modByKey["inventory"].Id, Key = "inv.items", Title = "Item Master", RoutePath = "/inv/items", Icon = "fa-boxes-stacked", SortOrder = 1 },
            new() { AppModuleId = modByKey["inventory"].Id, Key = "inv.transfers", Title = "Branch & Godown Transfers", RoutePath = "/inv/transfers", Icon = "fa-right-left", SortOrder = 2 },
            new() { AppModuleId = modByKey["inventory"].Id, Key = "inv.batches", Title = "Batches & Expiry", RoutePath = "/inv/batches", Icon = "fa-layer-group", SortOrder = 3 },
            new() { AppModuleId = modByKey["production"].Id, Key = "pm.workspace", Title = "Production, BOM & Job Cards", RoutePath = "/pm", Icon = "fa-industry", SortOrder = 1 },
            new() { AppModuleId = modByKey["billing"].Id, Key = "bill.pos", Title = "Fast POS Counter", RoutePath = "/bill/pos", Icon = "fa-cash-register", SortOrder = 1 },
            new() { AppModuleId = modByKey["billing"].Id, Key = "bill.tokens", Title = "6-Floor Token Billing", RoutePath = "/bill/tokens", Icon = "fa-basket-shopping", SortOrder = 2 },
            new() { AppModuleId = modByKey["billing"].Id, Key = "bill.orders", Title = "Sales Orders", RoutePath = "/bill/sales-orders", Icon = "fa-clipboard-list", SortOrder = 3 },
            new() { AppModuleId = modByKey["billing"].Id, Key = "bill.quotations", Title = "Quotations & Loadsheets", RoutePath = "/bill/quotations-loadsheets", Icon = "fa-file-signature", SortOrder = 4 },
            new() { AppModuleId = modByKey["billing"].Id, Key = "bill.sales", Title = "Sales Invoices", RoutePath = "/bill/sales", Icon = "fa-file-invoice-dollar", SortOrder = 5 },
            new() { AppModuleId = modByKey["billing"].Id, Key = "bill.purchases", Title = "Purchase Invoices", RoutePath = "/bill/purchases", Icon = "fa-cart-flatbed", SortOrder = 6 },
            new() { AppModuleId = modByKey["gst"].Id, Key = "gst.einvoice", Title = "E-Invoice & GSTR-1/2B", RoutePath = "/gst", Icon = "fa-shield-halved", SortOrder = 1 },
            new() { AppModuleId = modByKey["branchSync"].Id, Key = "sync.rules", Title = "Branch Sync Rules", RoutePath = "/gen/branch-sync-rules", Icon = "fa-code-branch", SortOrder = 1 },
            new() { AppModuleId = modByKey["general"].Id, Key = "gen.billtypes", Title = "Bill Types & Series", RoutePath = "/gen/document-types", Icon = "fa-hashtag", SortOrder = 1 },
            new() { AppModuleId = modByKey["general"].Id, Key = "gen.printDesigner", Title = "Print & Barcode Studio", RoutePath = "/gen/print-designer", Icon = "fa-print", SortOrder = 2 },
            new() { AppModuleId = modByKey["general"].Id, Key = "gen.settings", Title = "Settings Hub", RoutePath = "/settings", Icon = "fa-sliders", SortOrder = 3 }
        };

        var existingMenuKeys = (await masterDb.AppMenus.Select(m => m.Key).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var addedMenus = desiredMenus.Where(m => !existingMenuKeys.Contains(m.Key)).ToList();
        if (addedMenus.Count > 0)
        {
            masterDb.AppMenus.AddRange(addedMenus);
            await masterDb.SaveChangesAsync(ct);
        }

        // Seed or repair all 4 standard SaaS packages idempotently (ESSENTIAL, GROWTH, PRO, PRIME)
        var existingPackages = await masterDb.Packages
            .Include(p => p.Modules)
            .Include(p => p.Features)
            .ToDictionaryAsync(p => p.Code, StringComparer.OrdinalIgnoreCase, ct);

        foreach (var preset in PackageTierCatalogue.StandardPlans)
        {
            if (existingPackages.TryGetValue(preset.Code, out var existingPkg))
            {
                var hasAllowPolicy = existingPkg.Features.Any(f =>
                    f.FeatureKey.StartsWith(PackageTierCatalogue.AllowPrefix, StringComparison.OrdinalIgnoreCase));

                if (!hasAllowPolicy)
                {
                    var existingModIds = existingPkg.Modules.Select(m => m.AppModuleId).ToHashSet();
                    foreach (var modKey in preset.ModuleKeys)
                    {
                        if (modByKey.TryGetValue(modKey, out var mod) && !existingModIds.Contains(mod.Id))
                            existingPkg.Modules.Add(new PackageModule { PackageId = existingPkg.Id, AppModuleId = mod.Id });
                    }

                    var existingFeatKeys = existingPkg.Features.Select(f => f.FeatureKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    foreach (var feat in PackageTierCatalogue.BuildFeatureKeysWithSettings(preset))
                    {
                        if (!existingFeatKeys.Contains(feat))
                            existingPkg.Features.Add(new PackageFeature { PackageId = existingPkg.Id, FeatureKey = feat, IsEnabled = true });
                    }
                }
                continue;
            }

            var pkg = new Package
            {
                Code = preset.Code,
                Name = preset.Name,
                Description = preset.Description,
                Kind = preset.Kind,
                MonthlyPrice = preset.MonthlyPrice,
                YearlyPrice = preset.YearlyPrice,
                IsActive = true
            };

            foreach (var modKey in preset.ModuleKeys)
            {
                if (modByKey.TryGetValue(modKey, out var mod))
                    pkg.Modules.Add(new PackageModule { AppModuleId = mod.Id });
            }

            foreach (var feat in PackageTierCatalogue.BuildFeatureKeysWithSettings(preset))
                pkg.Features.Add(new PackageFeature { FeatureKey = feat, IsEnabled = true });

            foreach (var lim in preset.Limits)
                pkg.Limits.Add(new PackageLimit { LimitKey = lim.Key, MaxValue = lim.Value });

            masterDb.Packages.Add(pkg);
        }

        await masterDb.SaveChangesAsync(ct);
    }
}
