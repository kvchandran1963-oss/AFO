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

public sealed record UpsertBranchSyncRuleRequest(
    long? Id,
    string Name,
    long SourceBranchId,
    long TargetBranchId,
    BranchSyncEntityType EntityType,
    BranchSyncFilterMode FilterMode,
    RateAdjustmentMode RateAdjustmentMode,
    decimal RatePercent,
    bool ScalePurchaseRate,
    bool ScaleSalesRate,
    bool ScaleLandingCost,
    bool ScaleMrp,
    bool AutoPostInTargetBranch,
    int Priority,
    bool IsActive,
    IReadOnlyList<BranchSyncFilterInput> Filters,
    IReadOnlyList<BranchSyncOverrideInput> Overrides);

public sealed record BranchSyncFilterInput(string FilterTargetType, long TargetRecordId);
public sealed record BranchSyncOverrideInput(string TargetType, long TargetRecordId, SyncOverrideAction Action, decimal? CustomRatePercent);

[ApiController]
[Route("api/branch-sync-rules")]
[Authorize]
public sealed class BranchSyncRulesController : ControllerBase
{
    private readonly TenantDbContext _db;
    private readonly IBranchSyncEngine _syncEngine;

    public BranchSyncRulesController(TenantDbContext db, IBranchSyncEngine syncEngine)
    {
        _db = db;
        _syncEngine = syncEngine;
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<object>>> GetAll(CancellationToken ct)
    {
        var rules = await _db.BranchSyncRules
            .AsNoTracking()
            .Include(r => r.Filters)
            .Include(r => r.Overrides)
            .OrderBy(r => r.Priority)
            .ToListAsync(ct);

        return Ok(ApiResponse<object>.Ok(rules));
    }

    [HttpPost]
    public async Task<ActionResult<ApiResponse<object>>> Upsert([FromBody] UpsertBranchSyncRuleRequest request, CancellationToken ct)
    {
        if (request.SourceBranchId == request.TargetBranchId)
            return BadRequest(ApiResponse<object>.Fail("Source and target branches must be different."));

        BranchSyncRule rule;
        if (request.Id.HasValue && request.Id.Value > 0)
        {
            rule = await _db.BranchSyncRules
                .Include(r => r.Filters)
                .Include(r => r.Overrides)
                .FirstOrDefaultAsync(r => r.Id == request.Id.Value, ct)
                ?? throw new InvalidOperationException("Branch sync rule not found.");
            _db.BranchSyncRuleFilters.RemoveRange(rule.Filters);
            _db.BranchSyncRuleOverrides.RemoveRange(rule.Overrides);
        }
        else
        {
            rule = new BranchSyncRule();
            _db.BranchSyncRules.Add(rule);
        }

        rule.Name = request.Name.Trim();
        rule.SourceBranchId = request.SourceBranchId;
        rule.TargetBranchId = request.TargetBranchId;
        rule.EntityType = request.EntityType;
        rule.FilterMode = request.FilterMode;
        rule.RateAdjustmentMode = request.RateAdjustmentMode;
        rule.RatePercent = request.RatePercent;
        rule.ScalePurchaseRate = request.ScalePurchaseRate;
        rule.ScaleSalesRate = request.ScaleSalesRate;
        rule.ScaleLandingCost = request.ScaleLandingCost;
        rule.ScaleMrp = request.ScaleMrp;
        rule.AutoPostInTargetBranch = request.AutoPostInTargetBranch;
        rule.Priority = request.Priority;
        rule.IsActive = request.IsActive;

        foreach (var f in request.Filters)
            rule.Filters.Add(new BranchSyncRuleFilter { FilterTargetType = f.FilterTargetType, TargetRecordId = f.TargetRecordId });

        foreach (var o in request.Overrides)
            rule.Overrides.Add(new BranchSyncRuleOverride { TargetType = o.TargetType, TargetRecordId = o.TargetRecordId, Action = o.Action, CustomRatePercent = o.CustomRatePercent });

        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<object>.Ok(new { rule.Id, rule.Name }, "Branch sync rule saved."));
    }

    [HttpPost("simulate")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<BranchSyncDispatchResult>>>> Simulate(
        [FromBody] BranchSyncInput input,
        CancellationToken ct)
    {
        var results = await _syncEngine.EvaluateAndDispatchAsync(input, ct);
        return Ok(ApiResponse<IReadOnlyList<BranchSyncDispatchResult>>.Ok(results));
    }
}
