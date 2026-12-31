using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Models;
using Ofa.Domain.Entities.Tenant;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Api.Controllers;

[ApiController]
[Route("api/operations")]
[Authorize]
public sealed class OperationsController : ControllerBase
{
    private readonly TenantDbContext _db;
    private readonly IOperationsService _ops;
    private readonly ITenantContext _tenantContext;

    public OperationsController(TenantDbContext db, IOperationsService ops, ITenantContext tenantContext)
    {
        _db = db;
        _ops = ops;
        _tenantContext = tenantContext;
    }

    [HttpPost("sales-orders/{id:long}/convert")]
    public async Task<ActionResult<ApiResponse<SalesInvoice>>> ConvertSalesOrder(
        long id,
        [FromQuery] long documentTypeId = 1,
        [FromQuery] long financialYearId = 1,
        [FromQuery] string paymentMode = "Credit",
        CancellationToken ct = default)
    {
        var inv = await _ops.ConvertSalesOrderToSaleAsync(id, documentTypeId, financialYearId, paymentMode, _tenantContext.UserId ?? 0, ct);
        return Ok(ApiResponse<SalesInvoice>.Ok(inv, "Sales order converted to invoice."));
    }

    [HttpGet("stock-transfers")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<StockTransfer>>>> GetTransfers(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<StockTransfer>>.Ok(await _db.StockTransfers.AsNoTracking().OrderByDescending(t => t.Id).ToListAsync(ct)));

    [HttpPost("stock-transfers")]
    public async Task<ActionResult<ApiResponse<StockTransfer>>> CreateTransfer([FromBody] CreateStockTransferRequest request, CancellationToken ct)
    {
        var transfer = await _ops.CreateStockTransferAsync(request, _tenantContext.UserId ?? 0, ct);
        return Ok(ApiResponse<StockTransfer>.Ok(transfer, "Stock transfer posted."));
    }

    [HttpGet("boms")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<BillOfMaterial>>>> GetBoms(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<BillOfMaterial>>.Ok(
            await _db.BillsOfMaterial.AsNoTracking().Include(b => b.Materials).Include(b => b.Overheads).ToListAsync(ct)));

    [HttpPost("boms")]
    public async Task<ActionResult<ApiResponse<BillOfMaterial>>> CreateBom([FromBody] CreateBomRequest request, CancellationToken ct)
    {
        var bom = await _ops.CreateBomAsync(request, ct);
        return Ok(ApiResponse<BillOfMaterial>.Ok(bom, "BOM created."));
    }

    [HttpGet("production-entries")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ProductionEntry>>>> GetProductionEntries(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ProductionEntry>>.Ok(await _db.ProductionEntries.AsNoTracking().OrderByDescending(p => p.Id).ToListAsync(ct)));

    [HttpPost("production-entries")]
    public async Task<ActionResult<ApiResponse<ProductionEntry>>> PostProduction([FromBody] CreateProductionEntryRequest request, CancellationToken ct)
    {
        var entry = await _ops.PostProductionEntryAsync(request, _tenantContext.UserId ?? 0, ct);
        return Ok(ApiResponse<ProductionEntry>.Ok(entry, "Production entry posted."));
    }
}
