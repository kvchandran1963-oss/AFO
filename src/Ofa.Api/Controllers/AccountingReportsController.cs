using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Models;

namespace Ofa.Api.Controllers;

[ApiController]
[Route("api/accounting-reports")]
[Authorize]
public sealed class AccountingReportsController : ControllerBase
{
    private readonly IAccountingReportsService _reports;
    private readonly ITenantContext _tenantContext;

    public AccountingReportsController(IAccountingReportsService reports, ITenantContext tenantContext)
    {
        _reports = reports;
        _tenantContext = tenantContext;
    }

    [HttpGet("trial-balance")]
    public async Task<ActionResult<ApiResponse<TrialBalanceReportDto>>> GetTrialBalance(
        [FromQuery] long? branchId,
        [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate,
        CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var fyStart = new DateOnly(today.Month >= 4 ? today.Year : today.Year - 1, 4, 1);
        var result = await _reports.GetTrialBalanceAsync(
            branchId ?? _tenantContext.BranchId,
            fromDate ?? fyStart,
            toDate ?? today,
            ct);
        return Ok(ApiResponse<TrialBalanceReportDto>.Ok(result));
    }

    [HttpGet("profit-and-loss")]
    public async Task<ActionResult<ApiResponse<ProfitAndLossReportDto>>> GetProfitAndLoss(
        [FromQuery] long? branchId,
        [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate,
        CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var fyStart = new DateOnly(today.Month >= 4 ? today.Year : today.Year - 1, 4, 1);
        var result = await _reports.GetProfitAndLossAsync(
            branchId ?? _tenantContext.BranchId,
            fromDate ?? fyStart,
            toDate ?? today,
            ct);
        return Ok(ApiResponse<ProfitAndLossReportDto>.Ok(result));
    }

    [HttpGet("balance-sheet")]
    public async Task<ActionResult<ApiResponse<BalanceSheetReportDto>>> GetBalanceSheet(
        [FromQuery] long? branchId,
        [FromQuery] long financialYearId = 1,
        [FromQuery] DateOnly? asOfDate = null,
        CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var result = await _reports.GetBalanceSheetAsync(
            branchId ?? _tenantContext.BranchId,
            financialYearId,
            asOfDate ?? today,
            ct);
        return Ok(ApiResponse<BalanceSheetReportDto>.Ok(result));
    }

    [HttpGet("ledger-statement/{ledgerId:long}")]
    public async Task<ActionResult<ApiResponse<LedgerStatementDto>>> GetLedgerStatement(
        long ledgerId,
        [FromQuery] long? branchId,
        [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate,
        CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var fyStart = new DateOnly(today.Month >= 4 ? today.Year : today.Year - 1, 4, 1);
        var result = await _reports.GetLedgerStatementAsync(
            ledgerId,
            branchId ?? _tenantContext.BranchId,
            fromDate ?? fyStart,
            toDate ?? today,
            ct);
        return Ok(ApiResponse<LedgerStatementDto>.Ok(result));
    }

    [HttpGet("daybook")]
    public async Task<ActionResult<ApiResponse<DaybookReportDto>>> GetDaybook(
        [FromQuery] long? branchId,
        [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate,
        [FromQuery] string? sourceType,
        CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var result = await _reports.GetDaybookAsync(
            branchId ?? _tenantContext.BranchId,
            fromDate ?? today.AddDays(-7),
            toDate ?? today,
            sourceType,
            ct);
        return Ok(ApiResponse<DaybookReportDto>.Ok(result));
    }

    [HttpGet("cash-bank-book")]
    public async Task<ActionResult<ApiResponse<CashBankBookReportDto>>> GetCashBankBook(
        [FromQuery] long? branchId,
        [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate,
        CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var fyStart = new DateOnly(today.Month >= 4 ? today.Year : today.Year - 1, 4, 1);
        var result = await _reports.GetCashBankBookAsync(
            branchId ?? _tenantContext.BranchId,
            fromDate ?? fyStart,
            toDate ?? today,
            ct);
        return Ok(ApiResponse<CashBankBookReportDto>.Ok(result));
    }

    [HttpGet("bank-reconciliation")]
    public async Task<ActionResult<ApiResponse<BankReconciliationReportDto>>> GetBankReconciliation(
        [FromQuery] long ledgerId,
        [FromQuery] long? branchId,
        [FromQuery] DateOnly? asOfDate,
        CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var result = await _reports.GetBankReconciliationAsync(
            ledgerId,
            branchId ?? _tenantContext.BranchId,
            asOfDate ?? today,
            ct);
        return Ok(ApiResponse<BankReconciliationReportDto>.Ok(result));
    }

    [HttpPost("bank-reconciliation/mark")]
    public async Task<ActionResult<ApiResponse<object>>> MarkBankReconciled(
        [FromBody] MarkBankReconciledRequest request,
        CancellationToken ct)
    {
        var count = await _reports.MarkBankReconciledAsync(request, ct);
        return Ok(ApiResponse<object>.Ok(new { updatedCount = count }, $"{count} bank entries updated."));
    }

    [HttpGet("item-profit")]
    public async Task<ActionResult<ApiResponse<ItemProfitReportDto>>> GetItemProfit(
        [FromQuery] long? branchId,
        [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate,
        CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var fyStart = new DateOnly(today.Month >= 4 ? today.Year : today.Year - 1, 4, 1);
        var result = await _reports.GetItemProfitReportAsync(
            branchId ?? _tenantContext.BranchId,
            fromDate ?? fyStart,
            toDate ?? today,
            ct);
        return Ok(ApiResponse<ItemProfitReportDto>.Ok(result));
    }

    [HttpGet("dashboard-summary")]
    public async Task<ActionResult<ApiResponse<DashboardSummaryDto>>> GetDashboardSummary(
        [FromQuery] long? branchId,
        [FromQuery] int expiryLookaheadDays = 30,
        CancellationToken ct = default)
    {
        var result = await _reports.GetDashboardSummaryAsync(
            branchId ?? _tenantContext.BranchId,
            expiryLookaheadDays,
            ct);
        return Ok(ApiResponse<DashboardSummaryDto>.Ok(result));
    }
}
