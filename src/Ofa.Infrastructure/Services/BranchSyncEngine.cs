using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Services;

/// <summary>
/// Evaluates BranchSyncRules to automatically propagate eligible entries from SourceBranch to TargetBranches
/// with conditional item/category filtering, rate percentage scaling (e.g. 70%), per-item overrides, and loop prevention.
/// </summary>
public sealed class BranchSyncEngine : IBranchSyncEngine
{
    private readonly TenantDbContext _db;

    public BranchSyncEngine(TenantDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<BranchSyncDispatchResult>> EvaluateAndDispatchAsync(
        BranchSyncInput input,
        CancellationToken ct = default)
    {
        // Loop prevention: an entry already created by replication must never trigger downstream sync again
        if (input.OriginRecordId.HasValue)
        {
            return
            [
                new BranchSyncDispatchResult(
                    0, "LoopGuard", input.SourceBranchId, "SkippedLoopGuard", 100m,
                    input.PurchaseRate, input.SalesRate, input.LandingCost, input.Mrp,
                    "Source record originated from an earlier branch sync.")
            ];
        }

        var rules = await _db.BranchSyncRules
            .AsNoTracking()
            .Include(r => r.Filters)
            .Include(r => r.Overrides)
            .Where(r => r.IsActive && r.SourceBranchId == input.SourceBranchId && r.EntityType == input.EntityType)
            .OrderBy(r => r.Priority)
            .ToListAsync(ct);

        var results = new List<BranchSyncDispatchResult>(rules.Count);

        foreach (var rule in rules)
        {
            // 1. Check item/category override first
            var itemOverride = input.ItemId.HasValue
                ? rule.Overrides.FirstOrDefault(o => o.TargetType == "Item" && o.TargetRecordId == input.ItemId.Value)
                : null;
            var categoryOverride = itemOverride is null && input.CategoryId.HasValue
                ? rule.Overrides.FirstOrDefault(o => o.TargetType == "Category" && o.TargetRecordId == input.CategoryId.Value)
                : null;

            var activeOverride = itemOverride ?? categoryOverride;
            if (activeOverride?.Action == SyncOverrideAction.SkipSync)
            {
                await RecordLogAsync(rule, input, "SkippedByOverride", null, "Skipped by explicit item/category override.", ct);
                results.Add(new BranchSyncDispatchResult(
                    rule.Id, rule.Name, rule.TargetBranchId, "SkippedByOverride", 0m,
                    input.PurchaseRate, input.SalesRate, input.LandingCost, input.Mrp,
                    "Explicitly excluded by item/category override."));
                continue;
            }

            // 2. Check rule include/exclude filter when no positive override forced it
            if (activeOverride is null && !PassesFilter(rule, input))
            {
                await RecordLogAsync(rule, input, "SkippedByFilter", null, "Excluded by rule category/item-type/item filter.", ct);
                results.Add(new BranchSyncDispatchResult(
                    rule.Id, rule.Name, rule.TargetBranchId, "SkippedByFilter", 0m,
                    input.PurchaseRate, input.SalesRate, input.LandingCost, input.Mrp,
                    "Excluded by rule filter criteria."));
                continue;
            }

            // 3. Determine effective rate percentage (e.g. 70% rule, or 100% override for specific item)
            decimal effectivePercent = activeOverride?.CustomRatePercent
                ?? rule.RateAdjustmentMode switch
                {
                    RateAdjustmentMode.KeepSame => 100m,
                    RateAdjustmentMode.ScaleByPercentage => rule.RatePercent,
                    RateAdjustmentMode.MarkupPercentage => 100m + rule.RatePercent,
                    _ => 100m
                };

            var precision = Math.Clamp(input.Precision, 0, 4);
            var factor = effectivePercent / 100m;

            var targetPurchase = rule.ScalePurchaseRate ? Math.Round(input.PurchaseRate * factor, precision, MidpointRounding.AwayFromZero) : input.PurchaseRate;
            var targetSales = rule.ScaleSalesRate ? Math.Round(input.SalesRate * factor, precision, MidpointRounding.AwayFromZero) : input.SalesRate;
            var targetLanding = rule.ScaleLandingCost ? Math.Round(input.LandingCost * factor, precision, MidpointRounding.AwayFromZero) : input.LandingCost;
            var targetMrp = rule.ScaleMrp ? Math.Round(input.Mrp * factor, precision, MidpointRounding.AwayFromZero) : input.Mrp;

            var reason = activeOverride is not null
                ? $"Synced using item/category override rate ({effectivePercent:0.##}%)."
                : $"Synced using rule rate ({effectivePercent:0.##}%).";

            await RecordLogAsync(rule, input, "Synced", effectivePercent, reason, ct);

            results.Add(new BranchSyncDispatchResult(
                rule.Id, rule.Name, rule.TargetBranchId, "Synced", effectivePercent,
                targetPurchase, targetSales, targetLanding, targetMrp, reason));
        }

        await _db.SaveChangesAsync(ct);
        return results;
    }

    private static bool PassesFilter(BranchSyncRule rule, BranchSyncInput input)
    {
        if (rule.FilterMode == BranchSyncFilterMode.AllEligible) return true;

        var matched = rule.Filters.Any(f =>
            (f.FilterTargetType == "Item" && input.ItemId == f.TargetRecordId) ||
            (f.FilterTargetType == "Category" && input.CategoryId == f.TargetRecordId) ||
            (f.FilterTargetType == "ItemType" && input.ItemTypeId == f.TargetRecordId) ||
            (f.FilterTargetType == "Brand" && input.BrandId == f.TargetRecordId));

        return rule.FilterMode == BranchSyncFilterMode.IncludeSelected ? matched : !matched;
    }

    private async Task RecordLogAsync(
        BranchSyncRule rule,
        BranchSyncInput input,
        string outcome,
        decimal? appliedRatePercent,
        string details,
        CancellationToken ct)
    {
        _db.BranchSyncLogs.Add(new BranchSyncLog
        {
            BranchSyncRuleId = rule.Id,
            SourceBranchId = input.SourceBranchId,
            TargetBranchId = rule.TargetBranchId,
            EntityType = input.EntityType,
            SourceRecordId = input.SourceRecordId,
            Outcome = outcome,
            AppliedRatePercent = appliedRatePercent,
            Details = details
        });
        await Task.CompletedTask;
    }
}
