namespace Ofa.Application.DTOs;

public enum BatchConsumptionStrategy
{
    Fefo = 1, // First-Expired, First-Out (ideal for pharma/FMCG/food)
    Fifo = 2, // Oldest created batch first
    UnbatchedFirstThenFefo = 3, // Consume unbatched "" pool first, then FEFO batches
    StrictRequestedBatchOnly = 4
}

public sealed record BatchStockDto(
    long Id,
    long BranchId,
    long GodownId,
    long ItemId,
    string ItemCode,
    string ItemName,
    string BatchNo,
    DateOnly? ManufactureDate,
    DateOnly? ExpiryDate,
    int? DaysToExpiry,
    bool IsExpired,
    decimal AvailableQuantity,
    decimal AverageCost,
    decimal BatchMrp,
    decimal BatchSalesRate,
    string? BatchBarcode);

public sealed record BatchAllocationResult(
    string BatchNo,
    decimal QuantityAllocated,
    decimal UnitCost,
    DateOnly? ExpiryDate);

public sealed record ReconcileUnbatchedRequest(
    long BranchId,
    long GodownId,
    long FinancialYearId,
    long ItemId,
    string TargetBatchNo,
    DateOnly? ExpiryDate = null,
    decimal? BatchMrp = null,
    decimal? BatchSalesRate = null);
