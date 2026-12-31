using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Models;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Api.Controllers;

[ApiController]
[Route("api/document-types")]
[Authorize]
public sealed class DocumentTypesController : ControllerBase
{
    private readonly TenantDbContext _db;
    private readonly IDocumentNumberingService _numberingService;

    public DocumentTypesController(TenantDbContext db, IDocumentNumberingService numberingService)
    {
        _db = db;
        _numberingService = numberingService;
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<DocumentTypeDto>>>> GetActive(
        [FromQuery] long? branchId,
        [FromQuery] DocumentTransactionKind? kind,
        CancellationToken ct)
    {
        var items = await _numberingService.GetActiveDocumentTypesAsync(branchId, kind, ct);
        return Ok(ApiResponse<IReadOnlyList<DocumentTypeDto>>.Ok(items));
    }

    [HttpPost]
    public async Task<ActionResult<ApiResponse<object>>> Upsert([FromBody] UpsertDocumentTypeRequest request, CancellationToken ct)
    {
        DocumentType entity;
        if (request.Id.HasValue && request.Id.Value > 0)
        {
            entity = await _db.DocumentTypes.FirstOrDefaultAsync(d => d.Id == request.Id.Value, ct)
                ?? throw new InvalidOperationException("Document type not found.");
        }
        else
        {
            entity = new DocumentType();
            _db.DocumentTypes.Add(entity);
        }

        entity.Code = request.Code.Trim().ToUpperInvariant();
        entity.Name = request.Name.Trim();
        entity.RegionalName = request.RegionalName;
        entity.TransactionKind = request.TransactionKind;
        entity.BranchId = request.BranchId;
        entity.DefaultGodownId = request.DefaultGodownId;
        entity.DefaultCashLedgerId = request.DefaultCashLedgerId;
        entity.DefaultBankLedgerId = request.DefaultBankLedgerId;
        entity.Prefix = request.Prefix.Trim();
        entity.Separator = request.Separator;
        entity.Suffix = request.Suffix.Trim();
        entity.PaddingLength = request.PaddingLength;
        entity.StartingNumber = request.StartingNumber;
        entity.PrintFormatCode = request.PrintFormatCode;
        entity.RateTier = request.RateTier;
        entity.IsPos = request.IsPos;
        entity.ResetPerFinancialYear = request.ResetPerFinancialYear;
        entity.IsDefaultForBranch = request.IsDefaultForBranch;
        entity.IsActive = request.IsActive;

        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<object>.Ok(new { entity.Id, entity.Code }, "Document type saved."));
    }

    [HttpPost("{id:long}/issue-next")]
    public async Task<ActionResult<ApiResponse<IssuedDocumentNumberDto>>> IssueNext(
        long id,
        [FromQuery] long branchId,
        [FromQuery] long financialYearId,
        CancellationToken ct)
    {
        var issued = await _numberingService.IssueNextNumberAsync(id, branchId, financialYearId, ct);
        return Ok(ApiResponse<IssuedDocumentNumberDto>.Ok(issued));
    }
}
