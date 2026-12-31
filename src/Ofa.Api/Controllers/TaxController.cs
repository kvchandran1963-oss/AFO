using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Application.Settings;
using Ofa.Common.Models;
using Ofa.Common.Tax;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Api.Controllers;

[ApiController]
[Route("api/tax")]
[Authorize]
public sealed class TaxController : ControllerBase
{
    private readonly TenantDbContext _db;
    private readonly ISettingsService _settings;
    private readonly ITenantContext _tenantContext;

    public TaxController(TenantDbContext db, ISettingsService settings, ITenantContext tenantContext)
    {
        _db = db;
        _settings = settings;
        _tenantContext = tenantContext;
    }

    [HttpGet("slabs")]
    public async Task<ActionResult<ApiResponse<object>>> GetTaxSlabs(CancellationToken ct)
    {
        var slabs = await _db.TaxMasters.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.TotalRatePercent).ToListAsync(ct);
        var cesses = await _db.CessMasters.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Name).ToListAsync(ct);
        return Ok(ApiResponse<object>.Ok(new { slabs, cesses }));
    }

    [HttpPost("calculate-line")]
    public ActionResult<ApiResponse<TaxLineResult>> CalculateLine([FromBody] TaxLineInput input)
    {
        var result = TaxCalculator.CalculateLine(input);
        return Ok(ApiResponse<TaxLineResult>.Ok(result));
    }

    /// <summary>
    /// Runs the single authoritative DocumentCalculationEngine against the tenant's active Settings Hub rules.
    /// Guarantees 100% UI preview / saved invoice parity.
    /// </summary>
    [HttpPost("calculate-document")]
    public async Task<ActionResult<ApiResponse<DocumentCalculationResult>>> CalculateDocument(
        [FromBody] DocumentCalculationRequest request,
        [FromQuery] long? branchId,
        CancellationToken ct)
    {
        var resolved = await _settings.GetResolvedSettingsAsync(
            new SettingScopeContext(branchId ?? _tenantContext.BranchId, _tenantContext.GodownId, _tenantContext.UserId), ct);
        var snapshot = CalculationSettingsMapper.FromResolved(resolved, request.DocumentKind);
        var result = DocumentCalculationEngine.Calculate(request with { Settings = snapshot });
        return Ok(ApiResponse<DocumentCalculationResult>.Ok(result));
    }
}
