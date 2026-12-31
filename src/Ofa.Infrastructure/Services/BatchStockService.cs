using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Tenant;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Services;

/// <summary>
/// Flawless batch stock allocator supporting seamless Batch ON -&gt; OFF -&gt; ON transitions,
/// FEFO/FIFO auto-allocation, per-batch MRP/SalesRate/Expiry, and unbatched stock reconciliation.
/// </summary>
public sealed class BatchStockService : IBatchStockService
{
    private readonly TenantDbContext _db;
    private readonly IClock _clock;

    public BatchStockService(TenantDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task RecordInwardAsync(
        long branchId,
        long godownId,
        long financialYearId,
        long itemId,
        string? requestedBatchNo,
        DateOnly? manufactureDate,
        DateOnly? expiryDate,
        DateOnly txDate,
        string sourceType,
        long sourceDocumentId,
        string sourceDocumentNumber,
        decimal quantity,
        decimal unitCost,
        decimal batchMrp = 0m,
        decimal batchSalesRate = 0m,
        bool autoGenerateBatchIfMissing = false,
        CancellationToken ct = default)
    {
        if (quantity <= 0m) return;

        var batch = NormalizeBatch(requestedBatchNo);
        if (string.IsNullOrEmpty(batch) && autoGenerateBatchIfMissing)
        {
            var existingCount = await _db.ItemStockBalances.CountAsync(
                s => s.BranchId == branchId && s.ItemId == itemId, ct);
            batch = $"B-{txDate:yyMMdd}-{(existingCount + 1):D3}";
        }

        _db.ItemLedgerEntries.Add(new ItemLedgerEntry
        {
            BranchId = branchId,
            GodownId = godownId,
            FinancialYearId = financialYearId,
            ItemId = itemId,
            BatchNo = batch,
            TransactionDate = txDate,
            SourceType = sourceType,
            SourceDocumentId = sourceDocumentId,
            SourceDocumentNumber = sourceDocumentNumber,
            InQuantity = quantity,
            OutQuantity = 0m,
            UnitCost = unitCost
        });

        var bal = await _db.ItemStockBalances.FirstOrDefaultAsync(b =>
            b.BranchId == branchId && b.GodownId == godownId && b.ItemId == itemId && b.BatchNo == batch, ct);

        if (bal is null)
        {
            bal = new ItemStockBalance
            {
                BranchId = branchId,
                GodownId = godownId,
                ItemId = itemId,
                BatchNo = batch,
                ManufactureDate = manufactureDate,
                ExpiryDate = expiryDate,
                AvailableQuantity = quantity,
                AverageCost = unitCost,
                BatchMrp = batchMrp,
                BatchSalesRate = batchSalesRate
            };
            _db.ItemStockBalances.Add(bal);
        }
        else
        {
            if (unitCost > 0m && bal.AvailableQuantity + quantity > 0m)
            {
                var currentVal = Math.Max(0m, bal.AvailableQuantity) * bal.AverageCost;
                var incomingVal = quantity * unitCost;
                bal.AverageCost = Math.Round(
                    (currentVal + incomingVal) / (Math.Max(0m, bal.AvailableQuantity) + quantity),
                    4,
                    MidpointRounding.AwayFromZero);
            }

            bal.AvailableQuantity += quantity;
            if (manufactureDate.HasValue) bal.ManufactureDate = manufactureDate;
            if (expiryDate.HasValue) bal.ExpiryDate = expiryDate;
            if (batchMrp > 0m) bal.BatchMrp = batchMrp;
            if (batchSalesRate > 0m) bal.BatchSalesRate = batchSalesRate;
        }

        await _db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<BatchAllocationResult>> AllocateOutwardAsync(
        long branchId,
        long godownId,
        long financialYearId,
        long itemId,
        string? requestedBatchNo,
        DateOnly txDate,
        string sourceType,
        long sourceDocumentId,
        string sourceDocumentNumber,
        decimal quantity,
        decimal fallbackUnitCost,
        BatchConsumptionStrategy strategy = BatchConsumptionStrategy.UnbatchedFirstThenFefo,
        bool allowNegativeStock = true,
        CancellationToken ct = default)
    {
        if (quantity <= 0m) return [];

        var allocations = new List<BatchAllocationResult>();
        var explicitBatch = NormalizeBatch(requestedBatchNo);

        // Case 1: Explicit Batch requested
        if (!string.IsNullOrEmpty(explicitBatch))
        {
            var bal = await _db.ItemStockBalances.FirstOrDefaultAsync(b =>
                b.BranchId == branchId && b.GodownId == godownId && b.ItemId == itemId && b.BatchNo == explicitBatch, ct);

            var available = bal?.AvailableQuantity ?? 0m;
            if (!allowNegativeStock && available < quantity)
                throw new InvalidOperationException($"Insufficient stock in batch '{explicitBatch}' (Available: {available}, Requested: {quantity}).");

            var cost = bal is { AverageCost: > 0m } ? bal.AverageCost : fallbackUnitCost;
            await DeductSingleBatchAsync(bal, branchId, godownId, financialYearId, itemId, explicitBatch, txDate, sourceType, sourceDocumentId, sourceDocumentNumber, quantity, cost, ct);

            allocations.Add(new BatchAllocationResult(explicitBatch, quantity, cost, bal?.ExpiryDate));
            return allocations;
        }

        // Case 2: No Batch specified (Batch OFF or auto-FEFO/FIFO mode) -> drain existing positive batches cleanly!
        var candidates = await _db.ItemStockBalances
            .Where(b => b.BranchId == branchId && b.GodownId == godownId && b.ItemId == itemId && b.AvailableQuantity > 0m)
            .ToListAsync(ct);

        IEnumerable<ItemStockBalance> ordered = strategy switch
        {
            BatchConsumptionStrategy.Fefo => candidates
                .OrderBy(c => c.ExpiryDate ?? DateOnly.MaxValue)
                .ThenBy(c => c.CreatedAtUtc),
            BatchConsumptionStrategy.Fifo => candidates
                .OrderBy(c => c.CreatedAtUtc),
            _ => candidates
                .OrderByDescending(c => c.BatchNo == string.Empty) // unbatched pool first when switching off
                .ThenBy(c => c.ExpiryDate ?? DateOnly.MaxValue)
                .ThenBy(c => c.CreatedAtUtc)
        };

        var remaining = quantity;
        foreach (var candidate in ordered)
        {
            if (remaining <= 0m) break;

            var take = Math.Min(remaining, candidate.AvailableQuantity);
            var cost = candidate.AverageCost > 0m ? candidate.AverageCost : fallbackUnitCost;

            await DeductSingleBatchAsync(
                candidate, branchId, godownId, financialYearId, itemId, candidate.BatchNo,
                txDate, sourceType, sourceDocumentId, sourceDocumentNumber, take, cost, ct);

            allocations.Add(new BatchAllocationResult(candidate.BatchNo, take, cost, candidate.ExpiryDate));
            remaining -= take;
        }

        if (remaining > 0m)
        {
            if (!allowNegativeStock)
                throw new InvalidOperationException($"Insufficient total stock across batches for Item #{itemId} (Short by {remaining}).");

            var unbatched = await _db.ItemStockBalances.FirstOrDefaultAsync(b =>
                b.BranchId == branchId && b.GodownId == godownId && b.ItemId == itemId && b.BatchNo == string.Empty, ct);

            var cost = unbatched is { AverageCost: > 0m } ? unbatched.AverageCost : fallbackUnitCost;
            await DeductSingleBatchAsync(
                unbatched, branchId, godownId, financialYearId, itemId, string.Empty,
                txDate, sourceType, sourceDocumentId, sourceDocumentNumber, remaining, cost, ct);

            allocations.Add(new BatchAllocationResult(string.Empty, remaining, cost, null));
        }

        return allocations;
    }

    public async Task<IReadOnlyList<BatchStockDto>> GetAvailableBatchesAsync(
        long branchId,
        long? godownId,
        long? itemId,
        bool includeZeroStock = false,
        CancellationToken ct = default)
    {
        var query = _db.ItemStockBalances.AsNoTracking().Where(b => b.BranchId == branchId);
        if (godownId.HasValue) query = query.Where(b => b.GodownId == godownId.Value);
        if (itemId.HasValue) query = query.Where(b => b.ItemId == itemId.Value);
        if (!includeZeroStock) query = query.Where(b => b.AvailableQuantity != 0m);

        var rows = await query
            .OrderBy(b => b.ExpiryDate ?? DateOnly.MaxValue)
            .ThenBy(b => b.BatchNo)
            .ToListAsync(ct);

        var itemIds = rows.Select(r => r.ItemId).Distinct().ToList();
        var items = await _db.Items.AsNoTracking()
            .Where(i => itemIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, ct);

        var today = DateOnly.FromDateTime(_clock.UtcNow);
        return rows.Select(r =>
        {
            var itm = items.TryGetValue(r.ItemId, out var i) ? i : null;
            int? days = r.ExpiryDate.HasValue ? r.ExpiryDate.Value.DayNumber - today.DayNumber : null;
            return new BatchStockDto(
                r.Id,
                r.BranchId,
                r.GodownId,
                r.ItemId,
                itm?.Code ?? string.Empty,
                itm?.Name ?? $"Item #{r.ItemId}",
                string.IsNullOrEmpty(r.BatchNo) ? "UNBATCHED" : r.BatchNo,
                r.ManufactureDate,
                r.ExpiryDate,
                days,
                days.HasValue && days.Value < 0,
                r.AvailableQuantity,
                r.AverageCost,
                r.BatchMrp > 0m ? r.BatchMrp : itm?.Mrp ?? 0m,
                r.BatchSalesRate > 0m ? r.BatchSalesRate : itm?.SalesRate ?? 0m,
                r.BatchBarcode);
        }).ToList();
    }

    public async Task<IReadOnlyList<BatchStockDto>> GetExpiringBatchesAsync(
        long branchId,
        int withinDays = 30,
        CancellationToken ct = default)
    {
        var cutoff = DateOnly.FromDateTime(_clock.UtcNow).AddDays(withinDays);
        var all = await GetAvailableBatchesAsync(branchId, null, null, includeZeroStock: false, ct);
        return all.Where(b => b.ExpiryDate.HasValue && b.ExpiryDate.Value <= cutoff && b.AvailableQuantity > 0m).ToList();
    }

    public async Task<BatchStockDto> ReconcileUnbatchedToBatchAsync(
        ReconcileUnbatchedRequest request,
        CancellationToken ct = default)
    {
        var targetBatch = NormalizeBatch(request.TargetBatchNo);
        if (string.IsNullOrEmpty(targetBatch))
            throw new InvalidOperationException("Target batch number is required.");

        var unbatched = await _db.ItemStockBalances.FirstOrDefaultAsync(b =>
            b.BranchId == request.BranchId &&
            b.GodownId == request.GodownId &&
            b.ItemId == request.ItemId &&
            b.BatchNo == string.Empty, ct);

        if (unbatched is null || unbatched.AvailableQuantity == 0m)
            throw new InvalidOperationException("No unbatched stock balance to reconcile.");

        var qtyToMove = unbatched.AvailableQuantity;
        var today = DateOnly.FromDateTime(_clock.UtcNow);
        var cost = unbatched.AverageCost;

        // Clear unbatched balance via audit ledger entries
        if (qtyToMove > 0m)
        {
            await DeductSingleBatchAsync(
                unbatched, request.BranchId, request.GodownId, request.FinancialYearId, request.ItemId, string.Empty,
                today, "BatchReconcileOut", request.ItemId, $"RECON-{targetBatch}", qtyToMove, cost, ct);

            await RecordInwardAsync(
                request.BranchId, request.GodownId, request.FinancialYearId, request.ItemId, targetBatch,
                null, request.ExpiryDate, today, "BatchReconcileIn", request.ItemId, $"RECON-{targetBatch}",
                qtyToMove, cost, request.BatchMrp ?? 0m, request.BatchSalesRate ?? 0m, false, ct);
        }
        else
        {
            var absDeficit = Math.Abs(qtyToMove);
            await RecordInwardAsync(
                request.BranchId, request.GodownId, request.FinancialYearId, request.ItemId, string.Empty,
                null, null, today, "BatchReconcileClearDeficit", request.ItemId, $"RECON-{targetBatch}",
                absDeficit, cost, 0m, 0m, false, ct);

            var targetRow = await _db.ItemStockBalances.FirstOrDefaultAsync(b =>
                b.BranchId == request.BranchId && b.GodownId == request.GodownId && b.ItemId == request.ItemId && b.BatchNo == targetBatch, ct);
            await DeductSingleBatchAsync(
                targetRow, request.BranchId, request.GodownId, request.FinancialYearId, request.ItemId, targetBatch,
                today, "BatchReconcileAbsorbDeficit", request.ItemId, $"RECON-{targetBatch}", absDeficit, cost, ct);
        }

        var updated = await GetAvailableBatchesAsync(request.BranchId, request.GodownId, request.ItemId, includeZeroStock: true, ct);
        return updated.First(b => b.BatchNo == targetBatch);
    }

    private async Task DeductSingleBatchAsync(
        ItemStockBalance? existing,
        long branchId,
        long godownId,
        long financialYearId,
        long itemId,
        string batchNo,
        DateOnly txDate,
        string sourceType,
        long sourceDocumentId,
        string sourceDocumentNumber,
        decimal quantity,
        decimal unitCost,
        CancellationToken ct)
    {
        _db.ItemLedgerEntries.Add(new ItemLedgerEntry
        {
            BranchId = branchId,
            GodownId = godownId,
            FinancialYearId = financialYearId,
            ItemId = itemId,
            BatchNo = batchNo,
            TransactionDate = txDate,
            SourceType = sourceType,
            SourceDocumentId = sourceDocumentId,
            SourceDocumentNumber = sourceDocumentNumber,
            InQuantity = 0m,
            OutQuantity = quantity,
            UnitCost = unitCost
        });

        if (existing is null)
        {
            _db.ItemStockBalances.Add(new ItemStockBalance
            {
                BranchId = branchId,
                GodownId = godownId,
                ItemId = itemId,
                BatchNo = batchNo,
                AvailableQuantity = -quantity,
                AverageCost = unitCost
            });
        }
        else
        {
            existing.AvailableQuantity -= quantity;
        }

        await _db.SaveChangesAsync(ct);
    }

    private static string NormalizeBatch(string? batchNo) =>
        string.IsNullOrWhiteSpace(batchNo) ? string.Empty : batchNo.Trim().ToUpperInvariant();
}
