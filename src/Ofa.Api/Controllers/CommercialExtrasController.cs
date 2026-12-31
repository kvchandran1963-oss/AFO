using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Common.Models;
using Ofa.Domain.Entities.Tenant;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Api.Controllers;

[ApiController]
[Route("api/commercial-extras")]
[Authorize]
public sealed class CommercialExtrasController : ControllerBase
{
    private readonly TenantDbContext _db;
    private readonly ICommercialAndProductionExtrasService _svc;
    private readonly ITenantContext _ctx;

    public CommercialExtrasController(TenantDbContext db, ICommercialAndProductionExtrasService svc, ITenantContext ctx)
    {
        _db = db;
        _svc = svc;
        _ctx = ctx;
    }

    // --- Quotations, Delivery Notes & Loadsheets ---
    [HttpGet("quotations")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<SalesQuotation>>>> GetQuotations(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<SalesQuotation>>.Ok(
            await _db.SalesQuotations.AsNoTracking().Include(q => q.Lines).OrderByDescending(q => q.Id).ToListAsync(ct)));

    [HttpPost("quotations")]
    public async Task<ActionResult<ApiResponse<SalesQuotation>>> CreateQuotation([FromBody] CreateQuotationRequest request, CancellationToken ct)
        => Ok(ApiResponse<SalesQuotation>.Ok(await _svc.CreateQuotationAsync(request, _ctx.UserId ?? 0, ct), "Quotation saved."));

    [HttpPost("quotations/{id:long}/convert")]
    public async Task<ActionResult<ApiResponse<SalesInvoice>>> ConvertQuotation(
        long id, [FromQuery] long documentTypeId = 1, [FromQuery] long financialYearId = 1, [FromQuery] string paymentMode = "Credit", CancellationToken ct = default)
        => Ok(ApiResponse<SalesInvoice>.Ok(await _svc.ConvertQuotationToSalesAsync(id, documentTypeId, financialYearId, paymentMode, _ctx.UserId ?? 0, ct), "Quotation converted to invoice."));

    [HttpGet("delivery-notes")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<DeliveryNote>>>> GetDeliveryNotes(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<DeliveryNote>>.Ok(
            await _db.DeliveryNotes.AsNoTracking().Include(d => d.Lines).OrderByDescending(d => d.Id).ToListAsync(ct)));

    [HttpPost("delivery-notes")]
    public async Task<ActionResult<ApiResponse<DeliveryNote>>> CreateDeliveryNote([FromBody] CreateDeliveryNoteRequest request, CancellationToken ct)
        => Ok(ApiResponse<DeliveryNote>.Ok(await _svc.CreateDeliveryNoteAsync(request, _ctx.UserId ?? 0, ct), "Delivery note saved."));

    [HttpGet("loadsheets")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<Loadsheet>>>> GetLoadsheets(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<Loadsheet>>.Ok(
            await _db.Loadsheets.AsNoTracking().Include(l => l.Invoices).OrderByDescending(l => l.Id).ToListAsync(ct)));

    [HttpPost("loadsheets")]
    public async Task<ActionResult<ApiResponse<Loadsheet>>> CreateLoadsheet([FromBody] CreateLoadsheetRequest request, CancellationToken ct)
        => Ok(ApiResponse<Loadsheet>.Ok(await _svc.CreateLoadsheetAsync(request, _ctx.UserId ?? 0, ct), "Loadsheet created."));

    // --- Production Process Types, Grades, Job Cards & Material Issues ---
    [HttpGet("process-types")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ProductionProcessType>>>> GetProcessTypes(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ProductionProcessType>>.Ok(await _db.ProductionProcessTypes.AsNoTracking().OrderBy(p => p.SequenceOrder).ToListAsync(ct)));

    [HttpPost("process-types")]
    public async Task<ActionResult<ApiResponse<ProductionProcessType>>> CreateProcessType([FromBody] ProductionProcessType req, CancellationToken ct)
    {
        req.Code = req.Code.Trim().ToUpperInvariant();
        _db.ProductionProcessTypes.Add(req);
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ProductionProcessType>.Ok(req));
    }

    [HttpGet("grades")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ProductionGrade>>>> GetGrades(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ProductionGrade>>.Ok(await _db.ProductionGrades.AsNoTracking().OrderBy(g => g.Name).ToListAsync(ct)));

    [HttpPost("grades")]
    public async Task<ActionResult<ApiResponse<ProductionGrade>>> CreateGrade([FromBody] ProductionGrade req, CancellationToken ct)
    {
        req.Code = req.Code.Trim().ToUpperInvariant();
        if (req.Id > 0)
        {
            var existing = await _db.ProductionGrades.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Grade not found.");
            existing.Code = req.Code; existing.Name = req.Name.Trim(); existing.QualityNotes = req.QualityNotes; existing.IsActive = req.IsActive;
            await _db.SaveChangesAsync(ct);
            return Ok(ApiResponse<ProductionGrade>.Ok(existing));
        }
        _db.ProductionGrades.Add(req);
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ProductionGrade>.Ok(req));
    }

    [HttpGet("production-stages")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ProductionStage>>>> GetStages(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ProductionStage>>.Ok(await _db.ProductionStages.AsNoTracking().OrderBy(s => s.SequenceOrder).ToListAsync(ct)));

    [HttpPost("production-stages")]
    public async Task<ActionResult<ApiResponse<ProductionStage>>> UpsertStage([FromBody] ProductionStage req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) throw new InvalidOperationException("Stage Name is required.");
        var entity = req.Id > 0
            ? await _db.ProductionStages.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Stage not found.")
            : new ProductionStage();
        if (req.Id == 0) _db.ProductionStages.Add(entity);
        entity.Code = string.IsNullOrWhiteSpace(req.Code) ? $"STG-{req.SequenceOrder}" : req.Code.Trim().ToUpperInvariant();
        entity.Name = req.Name.Trim();
        entity.SequenceOrder = req.SequenceOrder;
        entity.RequiresPreviousStage = req.RequiresPreviousStage;
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ProductionStage>.Ok(entity, "Production stage saved."));
    }

    [HttpGet("production-statuses")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ProductionStatusMaster>>>> GetStatuses(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ProductionStatusMaster>>.Ok(await _db.ProductionStatuses.AsNoTracking().OrderBy(s => s.CompletionPercent).ToListAsync(ct)));

    [HttpPost("production-statuses")]
    public async Task<ActionResult<ApiResponse<ProductionStatusMaster>>> UpsertStatus([FromBody] ProductionStatusMaster req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) throw new InvalidOperationException("Status Name is required.");
        var entity = req.Id > 0
            ? await _db.ProductionStatuses.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Status not found.")
            : new ProductionStatusMaster();
        if (req.Id == 0) _db.ProductionStatuses.Add(entity);
        entity.Code = string.IsNullOrWhiteSpace(req.Code) ? req.Name.Trim().ToUpperInvariant() : req.Code.Trim().ToUpperInvariant();
        entity.Name = req.Name.Trim();
        entity.CompletionPercent = req.CompletionPercent;
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ProductionStatusMaster>.Ok(entity, "Production status saved."));
    }

    [HttpGet("production-labels")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ProductionFieldLabel>>>> GetLabels(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ProductionFieldLabel>>.Ok(await _db.ProductionFieldLabels.AsNoTracking().OrderBy(l => l.SequenceOrder).ToListAsync(ct)));

    [HttpPost("production-labels")]
    public async Task<ActionResult<ApiResponse<ProductionFieldLabel>>> UpsertLabel([FromBody] ProductionFieldLabel req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Label)) throw new InvalidOperationException("Label Name is required.");
        var entity = req.Id > 0
            ? await _db.ProductionFieldLabels.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Label not found.")
            : new ProductionFieldLabel();
        if (req.Id == 0) _db.ProductionFieldLabels.Add(entity);
        entity.Code = string.IsNullOrWhiteSpace(req.Code) ? $"LBL-{req.SequenceOrder}" : req.Code.Trim().ToUpperInvariant();
        entity.Label = req.Label.Trim();
        entity.FieldType = string.IsNullOrWhiteSpace(req.FieldType) ? "Text" : req.FieldType;
        entity.SequenceOrder = req.SequenceOrder;
        entity.OptionsCsv = req.OptionsCsv;
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ProductionFieldLabel>.Ok(entity, "Production field label saved."));
    }

    [HttpGet("job-cards")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ProductionJobCard>>>> GetJobCards(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ProductionJobCard>>.Ok(await _db.ProductionJobCards.AsNoTracking().OrderByDescending(j => j.Id).ToListAsync(ct)));

    [HttpPost("job-cards")]
    public async Task<ActionResult<ApiResponse<ProductionJobCard>>> CreateJobCard([FromBody] CreateJobCardRequest request, CancellationToken ct)
        => Ok(ApiResponse<ProductionJobCard>.Ok(await _svc.CreateJobCardAsync(request, _ctx.UserId ?? 0, ct), "Job card created."));

    [HttpPut("job-cards/{id:long}/stage")]
    public async Task<ActionResult<ApiResponse<ProductionJobCard>>> AdvanceJobCard(long id, [FromBody] AdvanceJobCardStageRequest request, CancellationToken ct)
        => Ok(ApiResponse<ProductionJobCard>.Ok(await _svc.AdvanceJobCardAsync(id, request, ct), "Job card updated."));

    [HttpGet("material-issues")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MaterialIssue>>>> GetMaterialIssues(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<MaterialIssue>>.Ok(
            await _db.MaterialIssues.AsNoTracking().Include(m => m.Lines).OrderByDescending(m => m.Id).ToListAsync(ct)));

    [HttpPost("material-issues")]
    public async Task<ActionResult<ApiResponse<MaterialIssue>>> IssueMaterials([FromBody] CreateMaterialIssueRequest request, CancellationToken ct)
        => Ok(ApiResponse<MaterialIssue>.Ok(await _svc.IssueMaterialsAsync(request, _ctx.UserId ?? 0, ct), "Materials issued."));

    // --- Price Lists, Multi-UOM & Kit Bundles ---
    [HttpGet("price-lists")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PriceList>>>> GetPriceLists(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<PriceList>>.Ok(
            await _db.PriceLists.AsNoTracking().Include(p => p.Items).OrderBy(p => p.Name).ToListAsync(ct)));

    [HttpPost("price-lists")]
    public async Task<ActionResult<ApiResponse<PriceList>>> UpsertPriceList([FromBody] UpsertPriceListRequest request, CancellationToken ct)
        => Ok(ApiResponse<PriceList>.Ok(await _svc.UpsertPriceListAsync(request, ct), "Price list saved."));

    [HttpGet("resolve-price")]
    public async Task<ActionResult<ApiResponse<ResolvedItemPriceDto>>> ResolvePrice(
        [FromQuery] long itemId, [FromQuery] long? customerId, [FromQuery] decimal quantity = 1m, [FromQuery] long? secondaryUnitId = null, CancellationToken ct = default)
        => Ok(ApiResponse<ResolvedItemPriceDto>.Ok(
            await _svc.ResolveEffectivePriceAsync(itemId, customerId, quantity, secondaryUnitId, DateOnly.FromDateTime(DateTime.UtcNow), ct)));

    [HttpGet("unit-conversions")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ItemUnitConversion>>>> GetUnitConversions([FromQuery] long? itemId, CancellationToken ct)
    {
        var q = _db.ItemUnitConversions.AsNoTracking().AsQueryable();
        if (itemId.HasValue) q = q.Where(u => u.ItemId == itemId.Value);
        return Ok(ApiResponse<IReadOnlyList<ItemUnitConversion>>.Ok(await q.ToListAsync(ct)));
    }

    [HttpPost("unit-conversions")]
    public async Task<ActionResult<ApiResponse<ItemUnitConversion>>> SaveUnitConversion([FromBody] ItemUnitConversion req, CancellationToken ct)
    {
        _db.ItemUnitConversions.Add(req);
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ItemUnitConversion>.Ok(req, "UOM conversion saved."));
    }

    [HttpGet("kit-bundles")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<KitBundle>>>> GetKitBundles(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<KitBundle>>.Ok(
            await _db.KitBundles.AsNoTracking().Include(k => k.Components).OrderBy(k => k.Name).ToListAsync(ct)));

    [HttpPost("kit-bundles")]
    public async Task<ActionResult<ApiResponse<KitBundle>>> CreateKitBundle([FromBody] CreateKitBundleRequest request, CancellationToken ct)
        => Ok(ApiResponse<KitBundle>.Ok(await _svc.CreateKitBundleAsync(request, ct), "Kit bundle saved."));
}
