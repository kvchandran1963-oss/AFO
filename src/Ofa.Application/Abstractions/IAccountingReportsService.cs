using Ofa.Application.DTOs;

namespace Ofa.Application.Abstractions;

public interface IAccountingReportsService
{
    Task<TrialBalanceReportDto> GetTrialBalanceAsync(
        long? branchId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default);

    Task<ProfitAndLossReportDto> GetProfitAndLossAsync(
        long? branchId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default);

    Task<BalanceSheetReportDto> GetBalanceSheetAsync(
        long? branchId,
        long financialYearId,
        DateOnly asOfDate,
        CancellationToken ct = default);

    Task<LedgerStatementDto> GetLedgerStatementAsync(
        long ledgerId,
        long? branchId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default);

    Task<DaybookReportDto> GetDaybookAsync(
        long? branchId,
        DateOnly fromDate,
        DateOnly toDate,
        string? sourceType = null,
        CancellationToken ct = default);

    Task<CashBankBookReportDto> GetCashBankBookAsync(
        long? branchId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default);

    Task<BankReconciliationReportDto> GetBankReconciliationAsync(
        long ledgerId,
        long? branchId,
        DateOnly asOfDate,
        CancellationToken ct = default);

    Task<int> MarkBankReconciledAsync(
        MarkBankReconciledRequest request,
        CancellationToken ct = default);

    Task<ItemProfitReportDto> GetItemProfitReportAsync(
        long? branchId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default);

    Task<DashboardSummaryDto> GetDashboardSummaryAsync(
        long? branchId,
        int expiryLookaheadDays = 30,
        CancellationToken ct = default);
}
