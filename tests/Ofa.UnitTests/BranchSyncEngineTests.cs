using Microsoft.EntityFrameworkCore;
using Ofa.Application.DTOs;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;
using Ofa.Infrastructure.Services;
using Xunit;

namespace Ofa.UnitTests;

public sealed class BranchSyncEngineTests
{
    private static TenantDbContext CreateInMemoryTenantDb()
    {
        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseInMemoryDatabase($"test_sync_{Guid.NewGuid()}")
            .Options;
        return new TenantDbContext(options, new SystemUtcClock());
    }

    [Fact]
    public async Task Evaluates_70PercentRateScaling_WithItemOverrideAndExclusion_AndPreventsLoops()
    {
        await using var db = CreateInMemoryTenantDb();

        // Branch 1 -> Branch 2 at 70% SalesRate, excluding Category 99, keeping Item 50 at 100%
        var rule = new BranchSyncRule
        {
            Name = "HO to Branch 2 (70%)",
            SourceBranchId = 1,
            TargetBranchId = 2,
            EntityType = BranchSyncEntityType.ItemMaster,
            FilterMode = BranchSyncFilterMode.ExcludeSelected,
            RateAdjustmentMode = RateAdjustmentMode.ScaleByPercentage,
            RatePercent = 70m,
            ScaleSalesRate = true,
            ScalePurchaseRate = false,
            IsActive = true
        };
        rule.Filters.Add(new BranchSyncRuleFilter { FilterTargetType = "Category", TargetRecordId = 99 });
        rule.Overrides.Add(new BranchSyncRuleOverride { TargetType = "Item", TargetRecordId = 50, Action = SyncOverrideAction.SyncWithCustomRate, CustomRatePercent = 100m });
        db.BranchSyncRules.Add(rule);
        await db.SaveChangesAsync();

        var engine = new BranchSyncEngine(db);

        // 1. Normal item -> scaled to 70%
        var normal = await engine.EvaluateAndDispatchAsync(new BranchSyncInput(
            1, 1001, null, BranchSyncEntityType.ItemMaster, 10, 1, 1, 1, 80m, 200m, 85m, 250m));
        Assert.Single(normal);
        Assert.Equal("Synced", normal[0].Outcome);
        Assert.Equal(70m, normal[0].AppliedRatePercent);
        Assert.Equal(140m, normal[0].TargetSalesRate);
        Assert.Equal(80m, normal[0].TargetPurchaseRate);

        // 2. Override item 50 -> keeps 100%
        var exempt = await engine.EvaluateAndDispatchAsync(new BranchSyncInput(
            1, 1002, null, BranchSyncEntityType.ItemMaster, 50, 1, 1, 1, 80m, 200m, 85m, 250m));
        Assert.Equal(100m, exempt[0].AppliedRatePercent);
        Assert.Equal(200m, exempt[0].TargetSalesRate);

        // 3. Excluded category 99 -> skipped
        var excluded = await engine.EvaluateAndDispatchAsync(new BranchSyncInput(
            1, 1003, null, BranchSyncEntityType.ItemMaster, 60, 99, 1, 1, 80m, 200m, 85m, 250m));
        Assert.Equal("SkippedByFilter", excluded[0].Outcome);

        // 4. Loop guard -> OriginRecordId != null must not re-sync
        var loopGuarded = await engine.EvaluateAndDispatchAsync(new BranchSyncInput(
            1, 1004, 555, BranchSyncEntityType.ItemMaster, 10, 1, 1, 1, 80m, 200m, 85m, 250m));
        Assert.Equal("SkippedLoopGuard", loopGuarded[0].Outcome);
    }
}
