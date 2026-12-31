using Ofa.Application.DTOs;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;

namespace Ofa.Application.Abstractions;

public interface IMasterSyncService
{
    Task<MasterManifestResponse> GetManifestAsync(CancellationToken ct = default);
    Task<MasterDeltaResponse> GetDeltaAsync(string entityName, long sinceVersion, CancellationToken ct = default);
    Task<long> BumpEntityVersionAsync(string entityName, CancellationToken ct = default);
}

public interface IApprovalService
{
    Task<DocumentApprovalStatus> EvaluateAndTrackAsync(
        DocumentTransactionKind kind,
        long branchId,
        long documentId,
        string documentNumber,
        decimal amount,
        CancellationToken ct = default);

    Task<ApprovalRecord> DecideAsync(ApprovalDecisionRequest request, long userId, CancellationToken ct = default);
}

public interface IPostingService
{
    Task AdjustStockAsync(
        long branchId,
        long godownId,
        long financialYearId,
        long itemId,
        string batchNo,
        DateOnly? expiryDate,
        DateOnly txDate,
        string sourceType,
        long sourceDocumentId,
        string sourceDocumentNumber,
        decimal inQty,
        decimal outQty,
        decimal unitCost,
        CancellationToken ct = default);

    Task PostLedgerEntriesAsync(
        long branchId,
        long financialYearId,
        DateOnly postingDate,
        string sourceType,
        long sourceDocumentId,
        string sourceDocumentNumber,
        string? narration,
        IReadOnlyList<(long LedgerId, long? CostCentreId, decimal Debit, decimal Credit)> entries,
        CancellationToken ct = default);
}

public interface ITransactionService
{
    Task<SalesOrder> CreateSalesOrderAsync(CreateSalesOrderRequest request, long userId, CancellationToken ct = default);
    Task<SalesInvoice> CreateSalesAsync(CreateSalesRequest request, long userId, CancellationToken ct = default);
    Task<PurchaseInvoice> CreatePurchaseAsync(CreatePurchaseRequest request, long userId, CancellationToken ct = default);
    Task<Voucher> CreateVoucherAsync(CreateVoucherRequest request, long userId, CancellationToken ct = default);
}
