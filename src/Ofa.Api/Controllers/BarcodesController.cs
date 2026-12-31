using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Models;
using Ofa.Domain.Entities.Tenant;
using Ofa.Infrastructure.Persistence;
using Ofa.Infrastructure.Services;

namespace Ofa.Api.Controllers;

[ApiController]
[Route("api/barcodes")]
[Authorize]
public sealed class BarcodesController : ControllerBase
{
    private readonly TenantDbContext _db;
    private readonly IBarcodeService _barcodeService;
    private readonly ITenantContext _tenantContext;

    public BarcodesController(TenantDbContext db, IBarcodeService barcodeService, ITenantContext tenantContext)
    {
        _db = db;
        _barcodeService = barcodeService;
        _tenantContext = tenantContext;
    }

    [HttpGet("templates")]
    public async Task<ActionResult<ApiResponse<object>>> GetTemplates(CancellationToken ct)
    {
        await PrintTemplateSeeder.EnsureDefaultsAsync(_db, ct);
        var templates = await _db.BarcodeTemplates.AsNoTracking()
            .OrderByDescending(t => t.IsDefault)
            .ThenBy(t => t.Name)
            .ToListAsync(ct);
        return Ok(ApiResponse<object>.Ok(templates));
    }

    [HttpPost("templates")]
    public async Task<ActionResult<ApiResponse<BarcodeTemplate>>> UpsertTemplate([FromBody] UpsertBarcodeTemplateRequest request, CancellationToken ct)
    {
        if (request.IsDefault)
        {
            var existingDefaults = await _db.BarcodeTemplates.Where(t => t.IsDefault).ToListAsync(ct);
            foreach (var d in existingDefaults) d.IsDefault = false;
        }

        BarcodeTemplate entity;
        if (request.Id.HasValue && request.Id.Value > 0)
        {
            entity = await _db.BarcodeTemplates.FirstOrDefaultAsync(t => t.Id == request.Id.Value, ct)
                ?? throw new InvalidOperationException("Barcode template not found.");
        }
        else
        {
            entity = new BarcodeTemplate();
            _db.BarcodeTemplates.Add(entity);
        }

        entity.Code = request.Code.Trim().ToUpperInvariant();
        entity.Name = request.Name.Trim();
        entity.Symbology = string.IsNullOrWhiteSpace(request.Symbology) ? "CODE128" : request.Symbology.Trim().ToUpperInvariant();
        entity.LabelsPerRow = Math.Clamp(request.LabelsPerRow, 1, 6);
        entity.WidthMm = Math.Clamp(request.WidthMm, 15m, 210m);
        entity.HeightMm = Math.Clamp(request.HeightMm, 10m, 297m);
        entity.LayoutConfigJson = string.IsNullOrWhiteSpace(request.LayoutConfigJson) ? "{}" : request.LayoutConfigJson;
        entity.IsDefault = request.IsDefault;

        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<BarcodeTemplate>.Ok(entity, "Barcode template saved."));
    }

    [HttpGet("sequences")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<BarcodeSequence>>>> GetSequences(CancellationToken ct)
    {
        var list = await _db.BarcodeSequences.AsNoTracking().OrderBy(s => s.Id).ToListAsync(ct);
        return Ok(ApiResponse<IReadOnlyList<BarcodeSequence>>.Ok(list));
    }

    [HttpPost("sequences")]
    public async Task<ActionResult<ApiResponse<BarcodeSequence>>> UpsertSequence([FromBody] UpsertBarcodeSequenceRequest request, CancellationToken ct)
    {
        BarcodeSequence seq;
        if (request.Id.HasValue && request.Id.Value > 0)
        {
            seq = await _db.BarcodeSequences.FirstOrDefaultAsync(s => s.Id == request.Id.Value, ct)
                ?? throw new InvalidOperationException("Barcode sequence not found.");
        }
        else
        {
            seq = new BarcodeSequence();
            _db.BarcodeSequences.Add(seq);
        }

        seq.BranchId = request.BranchId;
        seq.CategoryId = request.CategoryId;
        seq.Prefix = string.IsNullOrWhiteSpace(request.Prefix) ? "OFA" : request.Prefix.Trim().ToUpperInvariant();
        seq.Symbology = string.IsNullOrWhiteSpace(request.Symbology) ? "CODE128" : request.Symbology.Trim().ToUpperInvariant();
        if (request.LastIssuedNumber.HasValue && request.LastIssuedNumber.Value >= 0)
            seq.LastIssuedNumber = request.LastIssuedNumber.Value;
        seq.ZeroPadding = Math.Clamp(request.ZeroPadding, 4, 12);

        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<BarcodeSequence>.Ok(seq, "Barcode sequence saved."));
    }

    [HttpPost("next-code")]
    public async Task<ActionResult<ApiResponse<object>>> NextCode([FromQuery] long? branchId, [FromQuery] long? categoryId, CancellationToken ct)
    {
        var code = await _barcodeService.GenerateNextBarcodeAsync(branchId ?? _tenantContext.BranchId, categoryId, ct);
        return Ok(ApiResponse<object>.Ok(new { barcode = code }));
    }

    [HttpGet("print-batches")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<BarcodeBatchDto>>>> GetPrintBatches(CancellationToken ct)
    {
        var batches = await _db.BarcodePrintBatches
            .AsNoTracking()
            .Include(b => b.Items)
            .OrderByDescending(b => b.Id)
            .Take(25)
            .ToListAsync(ct);

        var result = batches.Select(batch => new BarcodeBatchDto(
            batch.Id,
            batch.BatchNumber,
            batch.SourceType,
            batch.TotalLabels,
            batch.Items.Select(i => new BarcodeBatchLineDto(
                i.ItemId, i.ItemCode, i.ItemName, i.BarcodeValue,
                i.BatchNo, i.ExpiryDate, i.Mrp, i.SalesRate, i.Quantity, i.Symbology)).ToList(),
            batch.BarcodeTemplateId)).ToList();

        return Ok(ApiResponse<IReadOnlyList<BarcodeBatchDto>>.Ok(result));
    }

    [HttpGet("print-batches/{id:long}")]
    public async Task<ActionResult<ApiResponse<BarcodeBatchDto>>> GetPrintBatchById(long id, CancellationToken ct)
    {
        var batch = await _db.BarcodePrintBatches
            .AsNoTracking()
            .Include(b => b.Items)
            .FirstOrDefaultAsync(b => b.Id == id, ct);

        if (batch is null)
            return NotFound(ApiResponse<BarcodeBatchDto>.Fail("Barcode print batch not found.", ErrorCodes.NotFound));

        var dto = new BarcodeBatchDto(
            batch.Id,
            batch.BatchNumber,
            batch.SourceType,
            batch.TotalLabels,
            batch.Items.Select(i => new BarcodeBatchLineDto(
                i.ItemId, i.ItemCode, i.ItemName, i.BarcodeValue,
                i.BatchNo, i.ExpiryDate, i.Mrp, i.SalesRate, i.Quantity, i.Symbology)).ToList(),
            batch.BarcodeTemplateId);

        return Ok(ApiResponse<BarcodeBatchDto>.Ok(dto));
    }

    [HttpPost("print-batches")]
    public async Task<ActionResult<ApiResponse<BarcodeBatchDto>>> CreatePrintBatch([FromBody] CreateBarcodeBatchRequest request, CancellationToken ct)
    {
        var batch = await _barcodeService.CreatePrintBatchAsync(request, _tenantContext.UserId ?? 0, ct);
        return Ok(ApiResponse<BarcodeBatchDto>.Ok(batch, "Barcode print batch created."));
    }
}
