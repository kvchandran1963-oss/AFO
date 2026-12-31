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
[Route("api/gst-compliance")]
[Authorize]
public sealed class GstComplianceController : ControllerBase
{
    private readonly TenantDbContext _db;
    private readonly IGstComplianceService _complianceService;
    private readonly IEntitlementsService _entitlements;
    private readonly ISettingsService _settings;
    private readonly ITenantContext _tenantContext;

    public GstComplianceController(
        TenantDbContext db,
        IGstComplianceService complianceService,
        IEntitlementsService entitlements,
        ISettingsService settings,
        ITenantContext tenantContext)
    {
        _db = db;
        _complianceService = complianceService;
        _entitlements = entitlements;
        _settings = settings;
        _tenantContext = tenantContext;
    }

    /// <summary>
    /// Returns tenant entitlement + per-user permission + masked GSP API Key/Secret status.
    /// Unauthorized tenants or users learn the feature exists as a locked add-on/permission without seeing secrets.
    /// </summary>
    [HttpGet("status")]
    public async Task<ActionResult<ApiResponse<GstPermissionStatusDto>>> GetStatus([FromQuery] long? branchId, CancellationToken ct)
    {
        var (eInvEntitled, eWayEntitled) = await GetFeatureEntitlementsAsync(ct);
        var (canConfigureKeys, canGenerateIrn, canView) = await GetUserPermissionsAsync(ct);

        var resolved = await _settings.GetResolvedSettingsAsync(
            new SettingScopeContext(branchId ?? _tenantContext.BranchId), ct);

        bool SettingBool(string key) =>
            resolved.Settings.FirstOrDefault(s => s.Key == key)?.Value is bool b && b;

        // Only expose masked key metadata if tenant is entitled AND user can configure keys or view status
        GstComplianceConfigSummaryDto? cfg = eInvEntitled && (canConfigureKeys || canView)
            ? await _complianceService.GetConfigSummaryAsync(branchId ?? _tenantContext.BranchId, ct)
            : null;

        return Ok(ApiResponse<GstPermissionStatusDto>.Ok(new GstPermissionStatusDto(
            eInvEntitled,
            eWayEntitled,
            SettingBool("tax.eInvoiceEnabled"),
            SettingBool("tax.eWayBillEnabled"),
            eInvEntitled && canConfigureKeys,
            eInvEntitled && canGenerateIrn,
            eInvEntitled && canView,
            cfg)));
    }

    [HttpPut("config")]
    public async Task<ActionResult<ApiResponse<GstComplianceConfigSummaryDto>>> SaveConfig(
        [FromBody] SaveGstConfigRequest request,
        CancellationToken ct)
    {
        var (eInvEntitled, _) = await GetFeatureEntitlementsAsync(ct);
        if (!eInvEntitled)
        {
            return StatusCode(StatusCodes.Status403Forbidden,
                ApiResponse<GstComplianceConfigSummaryDto>.Fail(
                    "E-Invoice API access is not enabled in your tenant subscription. Contact Platform SuperAdmin.",
                    ErrorCodes.Forbidden));
        }

        var (canConfigureKeys, _, _) = await GetUserPermissionsAsync(ct);
        if (!canConfigureKeys)
        {
            return StatusCode(StatusCodes.Status403Forbidden,
                ApiResponse<GstComplianceConfigSummaryDto>.Fail(
                    "You do not have permission ('gst.einvoice:configure_keys') to edit E-Invoice API Key & Secret.",
                    ErrorCodes.Forbidden));
        }

        var summary = await _complianceService.SaveConfigAsync(request, _tenantContext.UserId ?? 0, ct);
        return Ok(ApiResponse<GstComplianceConfigSummaryDto>.Ok(summary, "Encrypted GSP API Key & Secret saved."));
    }

    [HttpPost("e-invoice/generate-from-sales/{salesInvoiceId:long}")]
    public async Task<ActionResult<ApiResponse<EInvoiceStatusResultDto>>> GenerateFromSales(
        long salesInvoiceId,
        [FromQuery] EInvoiceSupplyType supplyType = EInvoiceSupplyType.B2B,
        CancellationToken ct = default)
    {
        var (eInvEntitled, _) = await GetFeatureEntitlementsAsync(ct);
        if (!eInvEntitled)
        {
            return StatusCode(StatusCodes.Status403Forbidden,
                ApiResponse<EInvoiceStatusResultDto>.Fail(
                    "E-Invoice IRN generation is a locked add-on for this tenant.",
                    ErrorCodes.Forbidden));
        }

        var (_, canGenerateIrn, _) = await GetUserPermissionsAsync(ct);
        if (!canGenerateIrn)
        {
            return StatusCode(StatusCodes.Status403Forbidden,
                ApiResponse<EInvoiceStatusResultDto>.Fail(
                    "You do not have permission ('gst.einvoice:generate_irn') to generate IRN.",
                    ErrorCodes.Forbidden));
        }

        var result = await _complianceService.GenerateEInvoiceFromSalesAsync(salesInvoiceId, supplyType, _tenantContext.UserId ?? 0, ct);
        return Ok(ApiResponse<EInvoiceStatusResultDto>.Ok(result, "E-Invoice IRN generated."));
    }

    [HttpGet("e-invoice/records")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<EInvoiceStatusResultDto>>>> GetEInvoiceRecords(CancellationToken ct)
    {
        var rows = await _db.EInvoiceRecords
            .AsNoTracking()
            .OrderByDescending(e => e.Id)
            .Take(50)
            .Select(e => new EInvoiceStatusResultDto(
                e.Id, e.SourceDocumentId, e.SourceDocumentNumber, e.SupplyType,
                e.Status, e.Irn, e.AckNumber, e.AckDateUtc, e.SignedQrCode, e.RequestPayloadJson))
            .ToListAsync(ct);

        return Ok(ApiResponse<IReadOnlyList<EInvoiceStatusResultDto>>.Ok(rows));
    }

    [HttpGet("gstr1-summary")]
    public async Task<ActionResult<ApiResponse<Gstr1SummaryDto>>> GetGstr1Summary(
        [FromQuery] long? branchId,
        [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate,
        CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var summary = await _complianceService.GetGstr1SummaryAsync(
            branchId ?? _tenantContext.BranchId,
            fromDate ?? monthStart,
            toDate ?? today,
            ct);

        return Ok(ApiResponse<Gstr1SummaryDto>.Ok(summary));
    }

    [HttpPost("e-invoice/preview")]
    public async Task<ActionResult<ApiResponse<EInvoicePayloadPreview>>> PreviewEInvoice(
        [FromBody] GenerateEInvoiceRequest request,
        CancellationToken ct)
    {
        var preview = await _complianceService.BuildEInvoicePayloadAsync(request, ct);
        return Ok(ApiResponse<EInvoicePayloadPreview>.Ok(preview));
    }

    [HttpPost("e-way-bill/preview")]
    public async Task<ActionResult<ApiResponse<EWayBillPayloadPreview>>> PreviewEWayBill(
        [FromBody] GenerateEWayBillRequest request,
        CancellationToken ct)
    {
        var preview = await _complianceService.BuildEWayBillPayloadAsync(request, ct);
        return Ok(ApiResponse<EWayBillPayloadPreview>.Ok(preview));
    }

    [HttpPost("gstr2b-match")]
    public async Task<ActionResult<ApiResponse<Gstr2bMatchReportDto>>> MatchGstr2b(
        [FromBody] Gstr2bMatchRequest request,
        CancellationToken ct)
    {
        var report = await _complianceService.MatchGstr2bAsync(request, ct);
        return Ok(ApiResponse<Gstr2bMatchReportDto>.Ok(report));
    }

    private async Task<(bool EInvoice, bool EWay)> GetFeatureEntitlementsAsync(CancellationToken ct)
    {
        if (_tenantContext.IsSuperAdmin || string.IsNullOrWhiteSpace(_tenantContext.TenantKey))
            return (true, true);

        var ent = await _entitlements.GetEntitlementsAsync(_tenantContext.TenantKey, ct);
        return (ent.Features.Contains("gst.einvoice"), ent.Features.Contains("gst.eway"));
    }

    private async Task<(bool ConfigureKeys, bool GenerateIrn, bool View)> GetUserPermissionsAsync(CancellationToken ct)
    {
        if (_tenantContext.IsSuperAdmin || _tenantContext.UserId is null or <= 0)
            return (true, true, true);

        var user = await _db.Users
            .AsNoTracking()
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Id == _tenantContext.UserId.Value, ct);

        if (user?.Role?.Code == "ADMIN")
            return (true, true, true);

        var perms = await _db.UserMenuPermissions
            .AsNoTracking()
            .Where(p => p.UserId == _tenantContext.UserId.Value && p.MenuKey == "gst.einvoice" && p.IsGranted)
            .Select(p => p.ActionKey)
            .ToListAsync(ct);

        var set = perms.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return (
            set.Contains("configure_keys"),
            set.Contains("generate_irn") || set.Contains("create") || set.Contains("approve"),
            set.Count > 0 || set.Contains("view"));
    }
}
