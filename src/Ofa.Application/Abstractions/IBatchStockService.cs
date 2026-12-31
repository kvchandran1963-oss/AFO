using Ofa.Application.DTOs;

namespace Ofa.Application.Abstractions;

/// <summary>
/// Centralized batch-aware stock allocation service.
/// Guarantees seamless stock &amp; batch integrity even when switching Batch Tracking ON -&gt; OFF -&gt; ON.
/// </summary>
public interface IBatchStockService
{
    Task RecordInwardAsync(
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
        CancellationToken ct = default);

    Task<IReadOnlyList<BatchAllocationResult>> AllocateOutwardAsync(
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
        CancellationToken ct = default);

    Task<IReadOnlyList<BatchStockDto>> GetAvailableBatchesAsync(
        long branchId,
        long? godownId,
        long? itemId,
        bool includeZeroStock = false,
        CancellationToken ct = default);

    Task<IReadOnlyList<BatchStockDto>> GetExpiringBatchesAsync(
        long branchId,
        int withinDays = 30,
        CancellationToken ct = default);

    Task<BatchStockDto> ReconcileUnbatchedToBatchAsync(
        ReconcileUnbatchedRequest request,
        CancellationToken ct = default);
}
