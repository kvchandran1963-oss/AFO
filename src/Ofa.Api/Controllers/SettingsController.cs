using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Models;

namespace Ofa.Api.Controllers;

[ApiController]
[Route("api/settings")]
[Authorize]
public sealed class SettingsController : ControllerBase
{
    private readonly ISettingsService _settingsService;
    private readonly ITenantContext _tenantContext;

    public SettingsController(ISettingsService settingsService, ITenantContext tenantContext)
    {
        _settingsService = settingsService;
        _tenantContext = tenantContext;
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<ResolvedSettingsResponse>>> GetAll(
        [FromQuery] long? branchId,
        [FromQuery] long? godownId,
        [FromQuery] long? terminalId,
        CancellationToken ct)
    {
        var scopeCtx = new SettingScopeContext(
            branchId ?? _tenantContext.BranchId,
            godownId ?? _tenantContext.GodownId,
            _tenantContext.UserId,
            terminalId);

        var result = await _settingsService.GetResolvedSettingsAsync(scopeCtx, ct);
        return Ok(ApiResponse<ResolvedSettingsResponse>.Ok(result));
    }

    [HttpPut]
    public async Task<ActionResult<ApiResponse<object>>> Save([FromBody] SaveSettingsRequest request, CancellationToken ct)
    {
        await _settingsService.SaveSettingsAsync(request, _tenantContext.UserId ?? 0, ct);
        return Ok(ApiResponse<object>.Ok(new { saved = request.Items.Count }, "Settings saved."));
    }
}
