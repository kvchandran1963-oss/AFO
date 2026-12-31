using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Ofa.Application.Abstractions;
using Ofa.Common.Models;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;

namespace Ofa.Api.Controllers;

[ApiController]
[Route("api/financial-control")]
[Authorize]
public sealed class FinancialControlController : ControllerBase
{
    private readonly IFinancialControlService _service;
    private readonly ITenantContext _tenantContext;

    public FinancialControlController(IFinancialControlService service, ITenantContext tenantContext)
    {
        _service = service;
        _tenantContext = tenantContext;
    }

    [HttpGet("financial-years")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<FinancialYear>>>> GetFinancialYears(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<FinancialYear>>.Ok(await _service.GetFinancialYearsAsync(ct)));

    [HttpPost("financial-years/transition")]
    public async Task<ActionResult<ApiResponse<object>>> TransitionFinancialYear(
        [FromBody] StartFinancialYearTransitionRequest request,
        CancellationToken ct)
    {
        var (newYear, syncResult) = await _service.TransitionFinancialYearAsync(request, _tenantContext.UserId ?? 0, ct);
        return Ok(ApiResponse<object>.Ok(new { financialYear = newYear, syncResult }, "Financial year transition saved."));
    }

    [HttpPost("financial-years/{id:long}/sync-opening")]
    public async Task<ActionResult<ApiResponse<FySyncResultDto>>> SyncOpening(
        long id,
        [FromBody] SyncFyOpeningRequest request,
        CancellationToken ct)
    {
        var result = await _service.SyncOpeningFromPreviousYearAsync(id, request, _tenantContext.UserId ?? 0, ct);
        return Ok(ApiResponse<FySyncResultDto>.Ok(result, "Opening balances & closing stock synced."));
    }

    [HttpGet("cheques")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ChequeRegisterEntry>>>> GetCheques(
        [FromQuery] long? branchId,
        [FromQuery] ChequeStatus? status,
        CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ChequeRegisterEntry>>.Ok(await _service.GetChequesAsync(branchId ?? _tenantContext.BranchId, status, ct)));

    [HttpPost("cheques")]
    public async Task<ActionResult<ApiResponse<ChequeRegisterEntry>>> RecordCheque(
        [FromBody] RecordChequeRequest request,
        CancellationToken ct)
    {
        var entry = await _service.RecordChequeAsync(request, _tenantContext.UserId ?? 0, ct);
        return Ok(ApiResponse<ChequeRegisterEntry>.Ok(entry, "Cheque recorded."));
    }

    [HttpPost("cheques/{id:long}/clear")]
    public async Task<ActionResult<ApiResponse<ChequeRegisterEntry>>> ClearCheque(
        long id,
        [FromQuery] DateOnly clearedDate,
        [FromQuery] long voucherDocTypeId = 3,
        CancellationToken ct = default)
    {
        var entry = await _service.ClearChequeAsync(id, clearedDate, voucherDocTypeId, _tenantContext.UserId ?? 0, ct);
        return Ok(ApiResponse<ChequeRegisterEntry>.Ok(entry, "Cheque cleared & posted."));
    }

    [HttpPost("cheques/{id:long}/bounce")]
    public async Task<ActionResult<ApiResponse<ChequeRegisterEntry>>> BounceCheque(
        long id,
        [FromQuery] DateOnly bouncedDate,
        [FromQuery] long voucherDocTypeId = 3,
        [FromQuery] string? remarks = null,
        CancellationToken ct = default)
    {
        var entry = await _service.BounceChequeAsync(id, bouncedDate, voucherDocTypeId, remarks, _tenantContext.UserId ?? 0, ct);
        return Ok(ApiResponse<ChequeRegisterEntry>.Ok(entry, "Cheque marked bounced."));
    }

    [HttpGet("stock-adjustments")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<StockAdjustment>>>> GetStockAdjustments(
        [FromQuery] long? branchId,
        CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<StockAdjustment>>.Ok(await _service.GetStockAdjustmentsAsync(branchId ?? _tenantContext.BranchId, ct)));

    [HttpPost("stock-adjustments")]
    public async Task<ActionResult<ApiResponse<StockAdjustment>>> PostStockAdjustment(
        [FromBody] CreateStockAdjustmentRequest request,
        CancellationToken ct)
    {
        var adj = await _service.PostStockAdjustmentAsync(request, _tenantContext.UserId ?? 0, ct);
        return Ok(ApiResponse<StockAdjustment>.Ok(adj, "Stock adjustment posted."));
    }
}
