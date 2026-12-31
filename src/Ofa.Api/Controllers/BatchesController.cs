using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Models;

namespace Ofa.Api.Controllers;

[ApiController]
[Route("api/batches")]
[Authorize]
public sealed class BatchesController : ControllerBase
{
    private readonly IBatchStockService _batchService;
    private readonly ITenantContext _tenantContext;

    public BatchesController(IBatchStockService batchService, ITenantContext tenantContext)
    {
        _batchService = batchService;
        _tenantContext = tenantContext;
    }

    [HttpGet("available")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<BatchStockDto>>>> GetAvailable(
        [FromQuery] long? branchId,
        [FromQuery] long? godownId,
        [FromQuery] long? itemId,
        [FromQuery] bool includeZeroStock = false,
        CancellationToken ct = default)
    {
        var list = await _batchService.GetAvailableBatchesAsync(
            branchId ?? _tenantContext.BranchId ?? 1, godownId, itemId, includeZeroStock, ct);
        return Ok(ApiResponse<IReadOnlyList<BatchStockDto>>.Ok(list));
    }

    [HttpGet("expiring")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<BatchStockDto>>>> GetExpiring(
        [FromQuery] long? branchId,
        [FromQuery] int withinDays = 30,
        CancellationToken ct = default)
    {
        var list = await _batchService.GetExpiringBatchesAsync(
            branchId ?? _tenantContext.BranchId ?? 1, withinDays, ct);
        return Ok(ApiResponse<IReadOnlyList<BatchStockDto>>.Ok(list));
    }

    [HttpPost("reconcile-unbatched")]
    public async Task<ActionResult<ApiResponse<BatchStockDto>>> ReconcileUnbatched(
        [FromBody] ReconcileUnbatchedRequest request,
        CancellationToken ct = default)
    {
        var result = await _batchService.ReconcileUnbatchedToBatchAsync(request, ct);
        return Ok(ApiResponse<BatchStockDto>.Ok(result, "Unbatched stock reconciled into batch."));
    }
}
