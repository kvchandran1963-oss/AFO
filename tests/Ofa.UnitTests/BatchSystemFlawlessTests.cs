using Microsoft.EntityFrameworkCore;
using Ofa.Application.DTOs;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Tenant;
using Ofa.Infrastructure.Persistence;
using Ofa.Infrastructure.Services;
using Xunit;

namespace Ofa.UnitTests;

public sealed class BatchSystemFlawlessTests
{
    private static TenantDbContext CreateDb()
    {
        var opt = new DbContextOptionsBuilder<TenantDbContext>().UseInMemoryDatabase($"batch_{Guid.NewGuid()}").Options;
        return new TenantDbContext(opt, new SystemUtcClock());
    }

    [Fact]
    public async Task BatchOn_ThenOff_ThenOnAgain_MaintainsExactFefoStockWithoutNegativeGhosts()
    {
        await using var db = CreateDb();
        var item = new Item { BranchId = 1, Code = "MED1", Name = "Vitamin C", CategoryId = 1, BaseUnitId = 1, PurchaseRate = 50m, SalesRate = 80m, Mrp = 90m };
        db.Items.Add(item);
        await db.SaveChangesAsync();

        var clock = new SystemUtcClock();
        var batchSvc = new BatchStockService(db, clock);

        // 1. Batch ON: purchase two batches with different expiry dates
        await batchSvc.RecordInwardAsync(1, 1, 1, item.Id, "B-JAN", null, new DateOnly(2027, 1, 31), new DateOnly(2026, 12, 1), "Purchase", 1, "PUR/1", 10m, 50m, 90m, 80m);
        await batchSvc.RecordInwardAsync(1, 1, 1, item.Id, "B-MAR", null, new DateOnly(2027, 3, 31), new DateOnly(2026, 12, 2), "Purchase", 2, "PUR/2", 5m, 52m, 95m, 85m);

        // 2. User turns Batch OFF: sells 12 units without specifying any batch!
        var allocations = await batchSvc.AllocateOutwardAsync(
            1, 1, 1, item.Id, requestedBatchNo: null, new DateOnly(2026, 12, 10),
            "Sales", 10, "INV/1", 12m, 50m, BatchConsumptionStrategy.UnbatchedFirstThenFefo);

        Assert.Equal(2, allocations.Count);
        Assert.Equal("B-JAN", allocations[0].BatchNo);
        Assert.Equal(10m, allocations[0].QuantityAllocated);
        Assert.Equal("B-MAR", allocations[1].BatchNo);
        Assert.Equal(2m, allocations[1].QuantityAllocated);

        // 3. User turns Batch ON again and purchases B-JUN
        await batchSvc.RecordInwardAsync(1, 1, 1, item.Id, "B-JUN", null, new DateOnly(2027, 6, 30), new DateOnly(2026, 12, 15), "Purchase", 3, "PUR/3", 8m, 55m, 100m, 90m);

        var available = await batchSvc.GetAvailableBatchesAsync(1, 1, item.Id, includeZeroStock: false);
        Assert.Equal(2, available.Count); // B-JAN is 0 so excluded; only B-MAR (3) and B-JUN (8), ZERO unbatched negative ghosts!
        Assert.Equal("B-MAR", available[0].BatchNo);
        Assert.Equal(3m, available[0].AvailableQuantity);
        Assert.Equal("B-JUN", available[1].BatchNo);
        Assert.Equal(8m, available[1].AvailableQuantity);
    }

    [Fact]
    public async Task ReconcileUnbatchedToBatch_MovesUnbatchedStockIntoNamedBatchCleanly()
    {
        await using var db = CreateDb();
        var item = new Item { BranchId = 1, Code = "ITM9", Name = "Oil Can", CategoryId = 1, BaseUnitId = 1, PurchaseRate = 100m, SalesRate = 130m };
        db.Items.Add(item);
        await db.SaveChangesAsync();

        var batchSvc = new BatchStockService(db, new SystemUtcClock());

        // Operated with Batch OFF -> unbatched stock of 6
        await batchSvc.RecordInwardAsync(1, 1, 1, item.Id, null, null, null, new DateOnly(2026, 12, 1), "Purchase", 1, "PUR/1", 6m, 100m);

        // Turned Batch ON -> assign unbatched stock to OP-2026
        var reconciled = await batchSvc.ReconcileUnbatchedToBatchAsync(new ReconcileUnbatchedRequest(
            1, 1, 1, item.Id, "OP-2026", new DateOnly(2027, 5, 1), 150m, 130m));

        Assert.Equal("OP-2026", reconciled.BatchNo);
        Assert.Equal(6m, reconciled.AvailableQuantity);
        Assert.Equal(150m, reconciled.BatchMrp);

        var all = await batchSvc.GetAvailableBatchesAsync(1, 1, item.Id, includeZeroStock: false);
        Assert.Single(all);
        Assert.Equal("OP-2026", all[0].BatchNo);
    }

    [Fact]
    public async Task GetExpiringBatches_DetectsNearExpiryItems()
    {
        await using var db = CreateDb();
        var item = new Item { BranchId = 1, Code = "MLK1", Name = "Dairy Pack", CategoryId = 1, BaseUnitId = 1 };
        db.Items.Add(item);
        await db.SaveChangesAsync();

        var batchSvc = new BatchStockService(db, new SystemUtcClock());
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        await batchSvc.RecordInwardAsync(1, 1, 1, item.Id, "NEAR-EXP", null, today.AddDays(10), today, "Purchase", 1, "P1", 5m, 20m);
        await batchSvc.RecordInwardAsync(1, 1, 1, item.Id, "SAFE-EXP", null, today.AddDays(180), today, "Purchase", 2, "P2", 20m, 20m);

        var expiring = await batchSvc.GetExpiringBatchesAsync(1, withinDays: 30);
        Assert.Single(expiring);
        Assert.Equal("NEAR-EXP", expiring[0].BatchNo);
    }
}
