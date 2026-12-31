using Ofa.Domain.Entities.Tenant;

namespace Ofa.Application.DTOs;

public sealed record TrialBalanceRowDto(
    long LedgerId,
    string LedgerCode,
    string LedgerName,
    long LedgerGroupId,
    string GroupName,
    AccountNature Nature,
    decimal OpeningDebit,
    decimal OpeningCredit,
    decimal PeriodDebit,
    decimal PeriodCredit,
    decimal ClosingDebit,
    decimal ClosingCredit);

public sealed record TrialBalanceReportDto(
    long? BranchId,
    DateOnly FromDate,
    DateOnly ToDate,
    decimal TotalOpeningDebit,
    decimal TotalOpeningCredit,
    decimal TotalPeriodDebit,
    decimal TotalPeriodCredit,
    decimal TotalClosingDebit,
    decimal TotalClosingCredit,
    decimal OpeningDifference,
    bool IsBalanced,
    IReadOnlyList<TrialBalanceRowDto> Rows);

public sealed record ProfitAndLossLedgerRowDto(
    long LedgerId,
    string LedgerCode,
    string LedgerName,
    decimal Amount);

/// <summary>
/// Hierarchical tree node supporting unlimited sub-group nesting for P&amp;L and Balance Sheet.
/// </summary>
public sealed record AccountGroupTreeNodeDto(
    long LedgerGroupId,
    string GroupCode,
    string GroupName,
    long? ParentGroupId,
    AccountNature Nature,
    bool AffectsGrossProfit,
    int Depth,
    decimal DirectAmount,
    decimal RolledUpAmount,
    IReadOnlyList<ProfitAndLossLedgerRowDto> Ledgers,
    IReadOnlyList<AccountGroupTreeNodeDto> Children);

public sealed record ProfitAndLossReportDto(
    long? BranchId,
    DateOnly FromDate,
    DateOnly ToDate,
    decimal OpeningStockValue,
    decimal ClosingStockValue,
    decimal DirectIncomeTotal,
    decimal DirectExpenseTotal,
    decimal GrossProfit,
    decimal GrossLoss,
    decimal GrossMarginPercent,
    decimal IndirectIncomeTotal,
    decimal IndirectExpenseTotal,
    decimal NetProfit,
    decimal NetLoss,
    decimal NetMarginPercent,
    IReadOnlyList<AccountGroupTreeNodeDto> DirectIncomeTree,
    IReadOnlyList<AccountGroupTreeNodeDto> DirectExpenseTree,
    IReadOnlyList<AccountGroupTreeNodeDto> IndirectIncomeTree,
    IReadOnlyList<AccountGroupTreeNodeDto> IndirectExpenseTree);

public sealed record BalanceSheetReportDto(
    long? BranchId,
    DateOnly AsOfDate,
    decimal ClosingStockValue,
    decimal NetProfitOrLoss,
    decimal OpeningBalanceDifference,
    decimal TotalAssets,
    decimal TotalLiabilitiesAndEquity,
    decimal Difference,
    bool IsBalanced,
    decimal WorkingCapital,
    decimal? CurrentRatio,
    IReadOnlyList<AccountGroupTreeNodeDto> AssetTree,
    IReadOnlyList<AccountGroupTreeNodeDto> LiabilityAndEquityTree);

public sealed record LedgerStatementLineDto(
    DateOnly PostingDate,
    string SourceType,
    string SourceDocumentNumber,
    string? Narration,
    decimal DebitAmount,
    decimal CreditAmount,
    decimal RunningBalance,
    string BalanceType);

public sealed record LedgerStatementDto(
    long LedgerId,
    string LedgerCode,
    string LedgerName,
    decimal OpeningBalance,
    string OpeningBalanceType,
    decimal ClosingBalance,
    string ClosingBalanceType,
    IReadOnlyList<LedgerStatementLineDto> Entries);

public sealed record DaybookEntryDto(
    long Id,
    DateOnly PostingDate,
    string SourceType,
    string DocumentNumber,
    string LedgerName,
    string? Narration,
    decimal DebitAmount,
    decimal CreditAmount);

public sealed record DaybookReportDto(
    DateOnly FromDate,
    DateOnly ToDate,
    decimal TotalDebit,
    decimal TotalCredit,
    IReadOnlyList<DaybookEntryDto> Entries);

public sealed record CashBankBookAccountDto(
    long LedgerId,
    string LedgerCode,
    string LedgerName,
    decimal OpeningBalance,
    string OpeningType,
    decimal TotalInflowDebit,
    decimal TotalOutflowCredit,
    decimal ClosingBalance,
    string ClosingType);

public sealed record CashBankBookReportDto(
    DateOnly FromDate,
    DateOnly ToDate,
    decimal TotalCashAndBankClosing,
    IReadOnlyList<CashBankBookAccountDto> Accounts);

public sealed record BankReconciliationRowDto(
    long LedgerEntryId,
    DateOnly PostingDate,
    string SourceType,
    string DocumentNumber,
    string? Narration,
    decimal DebitAmount,
    decimal CreditAmount,
    DateOnly? BankClearedDate,
    string? BankStatementRef,
    bool IsReconciled);

public sealed record BankReconciliationReportDto(
    long LedgerId,
    string LedgerCode,
    string LedgerName,
    DateOnly AsOfDate,
    decimal BookBalance,
    string BookBalanceType,
    decimal ClearedBalance,
    string ClearedBalanceType,
    decimal DepositsInTransitTotal,
    decimal UnclearedPaymentsTotal,
    IReadOnlyList<BankReconciliationRowDto> Entries);

public sealed record MarkBankReconciledItem(
    long LedgerEntryId,
    DateOnly? BankClearedDate,
    string? BankStatementRef);

public sealed record MarkBankReconciledRequest(
    IReadOnlyList<MarkBankReconciledItem> Items);

public sealed record ItemProfitRowDto(
    long ItemId,
    string ItemCode,
    string ItemName,
    string CategoryName,
    decimal SoldQty,
    decimal ReturnQty,
    decimal NetQty,
    decimal NetSalesValue,
    decimal TotalCost,
    decimal GrossProfit,
    decimal MarginPercent);

public sealed record ItemProfitReportDto(
    DateOnly FromDate,
    DateOnly ToDate,
    decimal TotalNetSales,
    decimal TotalCost,
    decimal TotalGrossProfit,
    decimal OverallMarginPercent,
    IReadOnlyList<ItemProfitRowDto> Rows);

public sealed record DashboardLowStockAlertDto(
    long ItemId,
    string ItemCode,
    string ItemName,
    decimal AvailableQuantity,
    decimal ReorderLevel);

public sealed record DashboardExpiringBatchDto(
    long ItemId,
    string ItemName,
    string BatchNo,
    DateOnly ExpiryDate,
    decimal AvailableQuantity);

public sealed record DashboardRecentSaleDto(
    long Id,
    string InvoiceNumber,
    DateOnly InvoiceDate,
    string CustomerName,
    decimal GrandTotal);

public sealed record DashboardSummaryDto(
    DateOnly Today,
    int TodaySalesCount,
    decimal TodaySalesTotal,
    decimal MonthSalesTotal,
    decimal TodayPurchasesTotal,
    decimal TodayReceiptsTotal,
    decimal TodayPaymentsTotal,
    decimal CashBalance,
    decimal BankBalance,
    decimal ReceivablesOutstanding,
    decimal PayablesOutstanding,
    int PendingApprovalsCount,
    int LowStockItemsCount,
    int ExpiringBatchesCount,
    IReadOnlyList<DashboardLowStockAlertDto> LowStockAlerts,
    IReadOnlyList<DashboardExpiringBatchDto> ExpiringBatches,
    IReadOnlyList<DashboardRecentSaleDto> RecentSales);

public sealed record Gstr2bEntryInput(
    string SupplierGstin,
    string SupplierName,
    string InvoiceNumber,
    DateOnly InvoiceDate,
    decimal TaxableValue,
    decimal IgstAmount,
    decimal CgstAmount,
    decimal SgstAmount,
    decimal CessAmount);

public sealed record Gstr2bMatchRequest(
    long? BranchId,
    DateOnly FromDate,
    DateOnly ToDate,
    IReadOnlyList<Gstr2bEntryInput> PortalEntries);

public sealed record Gstr2bMatchRowDto(
    string Status,
    string SupplierGstin,
    string SupplierName,
    string InvoiceNumber,
    DateOnly InvoiceDate,
    decimal BookTaxable,
    decimal BookTax,
    decimal PortalTaxable,
    decimal PortalTax,
    decimal VarianceAmount,
    long? PurchaseInvoiceId,
    string? Notes);

public sealed record Gstr2bMatchReportDto(
    DateOnly FromDate,
    DateOnly ToDate,
    int MatchedCount,
    int MismatchedCount,
    int MissingInBooksCount,
    int MissingInPortalCount,
    decimal TotalBookTax,
    decimal TotalPortalTax,
    decimal MatchedItcAmount,
    decimal AtRiskItcAmount,
    IReadOnlyList<Gstr2bMatchRowDto> Rows);
