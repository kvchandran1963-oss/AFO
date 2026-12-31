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
[Route("api/supermarket-tokens")]
[Authorize]
public sealed class SupermarketTokensController : ControllerBase
{
    private readonly TenantDbContext _db;
    private readonly ISupermarketTokenService _tokenService;
    private readonly ITenantContext _tenantContext;

    public SupermarketTokensController(
        TenantDbContext db,
        ISupermarketTokenService tokenService,
        ITenantContext tenantContext)
    {
        _db = db;
        _tokenService = tokenService;
        _tenantContext = tenantContext;
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<object>>> ListOpenTokens([FromQuery] long? branchId, CancellationToken ct)
    {
        var bid = branchId ?? _tenantContext.BranchId ?? 1;
        var tokens = await _db.ShoppingTokens
            .AsNoTracking()
            .Where(t => t.BranchId == bid && t.Status != ShoppingTokenStatus.Cancelled)
            .OrderByDescending(t => t.Id)
            .Select(t => new
            {
                t.Id,
                t.TokenCode,
                t.CaptureMethod,
                t.CustomerName,
                t.CustomerPhone,
                t.Status,
                LineCount = t.Lines.Count
            })
            .Take(100)
            .ToListAsync(ct);

        return Ok(ApiResponse<object>.Ok(tokens));
    }

    [HttpPost("open")]
    public async Task<ActionResult<ApiResponse<ConsolidatedTokenViewDto>>> OpenOrGet([FromBody] OpenTokenRequest request, CancellationToken ct)
    {
        var result = await _tokenService.OpenOrGetTokenAsync(request, ct);
        return Ok(ApiResponse<ConsolidatedTokenViewDto>.Ok(result, "Token ready."));
    }

    [HttpPost("{tokenCode}/items")]
    public async Task<ActionResult<ApiResponse<ConsolidatedTokenViewDto>>> AddFloorItems(
        string tokenCode,
        [FromBody] AddTokenFloorItemsRequest request,
        CancellationToken ct)
    {
        var result = await _tokenService.AddFloorItemsAsync(tokenCode, request, ct);
        return Ok(ApiResponse<ConsolidatedTokenViewDto>.Ok(result, "Floor items synced to token."));
    }

    [HttpGet("{tokenCode}")]
    public async Task<ActionResult<ApiResponse<ConsolidatedTokenViewDto>>> GetConsolidated(
        string tokenCode,
        [FromQuery] long? branchId,
        CancellationToken ct)
    {
        var result = await _tokenService.GetConsolidatedAsync(branchId ?? _tenantContext.BranchId ?? 1, tokenCode, ct);
        return Ok(ApiResponse<ConsolidatedTokenViewDto>.Ok(result));
    }

    [HttpPost("{tokenCode}/checkout-merge")]
    public async Task<ActionResult<ApiResponse<SalesInvoice>>> CheckoutMergeAll(
        string tokenCode,
        [FromBody] TokenMergeCheckoutRequest request,
        CancellationToken ct)
    {
        var invoice = await _tokenService.CheckoutMergeAllAsync(tokenCode, request, _tenantContext.UserId ?? 0, ct);
        return Ok(ApiResponse<SalesInvoice>.Ok(invoice, "All floor items merged into single invoice."));
    }

    [HttpPost("{tokenCode}/checkout-split")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<SalesInvoice>>>> CheckoutSplit(
        string tokenCode,
        [FromBody] TokenSplitCheckoutRequest request,
        CancellationToken ct)
    {
        var invoices = await _tokenService.CheckoutSplitAsync(tokenCode, request, _tenantContext.UserId ?? 0, ct);
        return Ok(ApiResponse<IReadOnlyList<SalesInvoice>>.Ok(invoices, $"Token split into {invoices.Count} invoice(s)."));
    }
}
