using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Ofa.Application.DTOs;
using Ofa.Common.Models;
using Ofa.Domain.Entities.Tenant;
using Ofa.Infrastructure.Persistence;
using Ofa.Infrastructure.Services;

namespace Ofa.Api.Controllers;

[ApiController]
[Route("api/print-formats")]
[Authorize]
public sealed class PrintFormatsController : ControllerBase
{
    private readonly TenantDbContext _db;

    public PrintFormatsController(TenantDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PrintTemplate>>>> GetAll(
        [FromQuery] string? documentKind,
        [FromQuery] long? branchId,
        CancellationToken ct)
    {
        await PrintTemplateSeeder.EnsureDefaultsAsync(_db, ct);

        var q = _db.PrintTemplates.AsNoTracking().Where(t => t.IsActive);
        if (!string.IsNullOrWhiteSpace(documentKind))
        {
            q = q.Where(t => t.DocumentKind == documentKind || t.DocumentKind == "All");
        }
        if (branchId.HasValue)
        {
            q = q.Where(t => t.BranchId == null || t.BranchId == branchId.Value);
        }

        var list = await q
            .OrderByDescending(t => t.IsDefault)
            .ThenBy(t => t.DocumentKind)
            .ThenBy(t => t.Name)
            .ToListAsync(ct);

        return Ok(ApiResponse<IReadOnlyList<PrintTemplate>>.Ok(list));
    }

    [HttpPost]
    public async Task<ActionResult<ApiResponse<PrintTemplate>>> Upsert([FromBody] UpsertPrintTemplateRequest request, CancellationToken ct)
    {
        var docKind = string.IsNullOrWhiteSpace(request.DocumentKind) ? "Sales" : request.DocumentKind.Trim();

        if (request.IsDefault)
        {
            var prevDefaults = await _db.PrintTemplates
                .Where(t => t.DocumentKind == docKind && t.IsDefault)
                .ToListAsync(ct);
            foreach (var d in prevDefaults) d.IsDefault = false;
        }

        PrintTemplate entity;
        if (request.Id.HasValue && request.Id.Value > 0)
        {
            entity = await _db.PrintTemplates.FirstOrDefaultAsync(t => t.Id == request.Id.Value, ct)
                ?? throw new InvalidOperationException("Print template not found.");
        }
        else
        {
            entity = new PrintTemplate();
            _db.PrintTemplates.Add(entity);
        }

        entity.BranchId = request.BranchId;
        entity.Code = request.Code.Trim().ToUpperInvariant();
        entity.Name = request.Name.Trim();
        entity.DocumentKind = docKind;
        entity.PaperSize = string.IsNullOrWhiteSpace(request.PaperSize) ? "A4" : request.PaperSize.Trim().ToUpperInvariant();
        entity.Orientation = string.IsNullOrWhiteSpace(request.Orientation) ? "P" : request.Orientation.Trim().ToUpperInvariant();
        entity.LayoutStyle = string.IsNullOrWhiteSpace(request.LayoutStyle) ? "CLASSIC" : request.LayoutStyle.Trim().ToUpperInvariant();
        entity.AccentColor = string.IsNullOrWhiteSpace(request.AccentColor) ? "#1e293b" : request.AccentColor.Trim();
        entity.FontSizePx = Math.Clamp(request.FontSizePx, 8, 18);
        entity.LayoutConfigJson = string.IsNullOrWhiteSpace(request.LayoutConfigJson) ? "{}" : request.LayoutConfigJson;
        entity.IsDefault = request.IsDefault;
        entity.IsActive = request.IsActive;

        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<PrintTemplate>.Ok(entity, "Print format saved."));
    }

    [HttpPost("{id:long}/set-default")]
    public async Task<ActionResult<ApiResponse<PrintTemplate>>> SetDefault(long id, CancellationToken ct)
    {
        var entity = await _db.PrintTemplates.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (entity is null)
            return NotFound(ApiResponse<PrintTemplate>.Fail("Print template not found.", ErrorCodes.NotFound));

        var prevDefaults = await _db.PrintTemplates
            .Where(t => t.DocumentKind == entity.DocumentKind && t.IsDefault && t.Id != id)
            .ToListAsync(ct);
        foreach (var d in prevDefaults) d.IsDefault = false;

        entity.IsDefault = true;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<PrintTemplate>.Ok(entity, $"{entity.Name} is now the active default for {entity.DocumentKind}."));
    }

    [HttpDelete("{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> Delete(long id, CancellationToken ct)
    {
        var entity = await _db.PrintTemplates.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (entity is null)
            return NotFound(ApiResponse<object>.Fail("Print template not found.", ErrorCodes.NotFound));

        entity.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Print format deleted."));
    }
}
