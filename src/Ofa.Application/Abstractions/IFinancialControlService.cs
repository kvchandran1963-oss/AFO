using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;

namespace Ofa.Application.Abstractions;

public sealed record StartFinancialYearTransitionRequest(
    FinancialYearSplitMode SplitMode,
    string NewCode,
    DateOnly StartDate,
    DateOnly EndDate,
    DateOnly? CutoffDate = null,
    string? InvoicePrefixCode = null,
    bool DeferOpeningSync = false,
    bool IncludeOpeningBalances = true,
    bool IncludeOpeningStock = true,
    bool LockPriorYear = false,
    bool? ResetDocumentNumbers = null);

public sealed record SyncFyOpeningRequest(
    bool IncludeOpeningBalances = true,
    bool IncludeOpeningStock = true,
    bool LockPriorYear = false);

public sealed record FySyncResultDto(
    long FinancialYearId,
    string FinancialYearCode,
    FyOpeningSyncStatus OpeningSyncStatus,
    int LedgersSyncedCount,
    int StockBatchesSyncedCount,
    decimal NetProfitTransferred,
    decimal TotalOpeningStockValue,
    DateTime SyncedAtUtc);

public sealed record RecordChequeRequest(
    long BranchId,
    long FinancialYearId,
    ChequeDirection Direction,
    string ChequeNumber,
    DateOnly ChequeDate,
    string? DrawerBankName,
    long BankLedgerId,
    long PartyLedgerId,
    decimal Amount,
    string? Remarks);

public sealed record StockAdjustmentLineInput(
    long ItemId,
    string? BatchNo,
    decimal CountedOrDeltaQuantity,
    decimal? OverrideUnitCost = null);

public sealed record CreateStockAdjustmentRequest(
    long BranchId,
    long DocumentTypeId,
    long FinancialYearId,
    long GodownId,
    DateOnly AdjustmentDate,
    StockAdjustmentKind Kind,
    string? Remarks,
    IReadOnlyList<StockAdjustmentLineInput> Lines);

public interface IFinancialControlService
{
    Task<IReadOnlyList<FinancialYear>> GetFinancialYearsAsync(CancellationToken ct = default);
    Task<(FinancialYear NewYear, FySyncResultDto? SyncResult)> TransitionFinancialYearAsync(
        StartFinancialYearTransitionRequest request, long userId, CancellationToken ct = default);
    Task<FySyncResultDto> SyncOpeningFromPreviousYearAsync(
        long targetFinancialYearId, SyncFyOpeningRequest request, long userId, CancellationToken ct = default);

    Task<IReadOnlyList<ChequeRegisterEntry>> GetChequesAsync(long? branchId, ChequeStatus? status, CancellationToken ct = default);
    Task<ChequeRegisterEntry> RecordChequeAsync(RecordChequeRequest request, long userId, CancellationToken ct = default);
    Task<ChequeRegisterEntry> ClearChequeAsync(long chequeId, DateOnly clearedDate, long voucherDocTypeId, long userId, CancellationToken ct = default);
    Task<ChequeRegisterEntry> BounceChequeAsync(long chequeId, DateOnly bouncedDate, long voucherDocTypeId, string? remarks, long userId, CancellationToken ct = default);

    Task<IReadOnlyList<StockAdjustment>> GetStockAdjustmentsAsync(long? branchId, CancellationToken ct = default);
    Task<StockAdjustment> PostStockAdjustmentAsync(CreateStockAdjustmentRequest request, long userId, CancellationToken ct = default);
}
