using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Models;

namespace Ofa.Api.Controllers;

[ApiController]
[Route("api/master-sync")]
[Authorize]
public sealed class MasterSyncController : ControllerBase
{
    private readonly IMasterSyncService _syncService;

    public MasterSyncController(IMasterSyncService syncService)
    {
        _syncService = syncService;
    }

    [HttpGet("manifest")]
    public async Task<ActionResult<ApiResponse<MasterManifestResponse>>> GetManifest(CancellationToken ct)
    {
        var manifest = await _syncService.GetManifestAsync(ct);
        return Ok(ApiResponse<MasterManifestResponse>.Ok(manifest));
    }

    [HttpGet("delta")]
    public async Task<ActionResult<ApiResponse<MasterDeltaResponse>>> GetDelta(
        [FromQuery] string entity,
        [FromQuery] long sinceVersion = 0,
        CancellationToken ct = default)
    {
        var delta = await _syncService.GetDeltaAsync(entity, sinceVersion, ct);
        return Ok(ApiResponse<MasterDeltaResponse>.Ok(delta));
    }
}
