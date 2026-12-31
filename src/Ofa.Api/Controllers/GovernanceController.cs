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
[Route("api/governance")]
[Authorize]
public sealed class GovernanceController : ControllerBase
{
    private readonly TenantDbContext _db;
    private readonly MasterDbContext _masterDb;
    private readonly IApprovalService _approvalService;
    private readonly ITenantContext _tenantContext;

    public GovernanceController(
        TenantDbContext db,
        MasterDbContext masterDb,
        IApprovalService approvalService,
        ITenantContext tenantContext)
    {
        _db = db;
        _masterDb = masterDb;
        _approvalService = approvalService;
        _tenantContext = tenantContext;
    }

    [HttpGet("users")]
    public async Task<ActionResult<ApiResponse<object>>> GetUsers(CancellationToken ct)
    {
        var users = await _db.Users.AsNoTracking()
            .Include(u => u.Role)
            .OrderBy(u => u.FullName)
            .Select(u => new { u.Id, u.Username, u.FullName, u.Email, RoleName = u.Role != null ? u.Role.Name : "User", u.IsActive })
            .ToListAsync(ct);

        return Ok(ApiResponse<object>.Ok(users));
    }

    [HttpGet("menu-catalog")]
    public async Task<ActionResult<ApiResponse<object>>> GetMenuCatalog(CancellationToken ct)
    {
        var menus = await _masterDb.AppMenus.AsNoTracking()
            .Include(m => m.AppModule)
            .OrderBy(m => m.AppModuleId)
            .ThenBy(m => m.SortOrder)
            .Select(m => new { m.Key, m.Title, m.RoutePath, ModuleName = m.AppModule != null ? m.AppModule.Name : "" })
            .ToListAsync(ct);

        return Ok(ApiResponse<object>.Ok(menus));
    }

    [HttpGet("menu-permissions/{userId:long}")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MenuPermissionEntryDto>>>> GetUserPermissions(long userId, CancellationToken ct)
    {
        var list = await _db.UserMenuPermissions.AsNoTracking()
            .Where(p => p.UserId == userId)
            .Select(p => new MenuPermissionEntryDto(p.MenuKey, p.ActionKey, p.IsGranted))
            .ToListAsync(ct);

        return Ok(ApiResponse<IReadOnlyList<MenuPermissionEntryDto>>.Ok(list));
    }

    [HttpPut("menu-permissions")]
    public async Task<ActionResult<ApiResponse<object>>> SaveUserPermissions([FromBody] SaveUserPermissionsRequest request, CancellationToken ct)
    {
        var existing = await _db.UserMenuPermissions.Where(p => p.UserId == request.UserId).ToListAsync(ct);
        _db.UserMenuPermissions.RemoveRange(existing);

        foreach (var item in request.Permissions)
        {
            _db.UserMenuPermissions.Add(new UserMenuPermission
            {
                UserId = request.UserId,
                MenuKey = item.MenuKey,
                ActionKey = item.ActionKey,
                IsGranted = item.IsGranted
            });
        }

        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<object>.Ok(new { saved = request.Permissions.Count }, "Menu permissions saved."));
    }

    [HttpGet("approval-rules")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ApprovalRuleDto>>>> GetApprovalRules(CancellationToken ct)
    {
        var rules = await _db.ApprovalRules.AsNoTracking()
            .OrderBy(r => r.TransactionKind)
            .Select(r => new ApprovalRuleDto(
                r.Id, r.TransactionKind, r.BranchId, r.IsApprovalRequired,
                r.RequiredLevels, r.AutoApproveBelowAmount, r.ApproverRoleId,
                r.RequireManagerPin, r.IsActive))
            .ToListAsync(ct);

        return Ok(ApiResponse<IReadOnlyList<ApprovalRuleDto>>.Ok(rules));
    }

    [HttpPost("approval-rules")]
    public async Task<ActionResult<ApiResponse<ApprovalRuleDto>>> UpsertApprovalRule([FromBody] UpsertApprovalRuleRequest request, CancellationToken ct)
    {
        ApprovalRule entity;
        if (request.Id.HasValue && request.Id.Value > 0)
        {
            entity = await _db.ApprovalRules.FirstOrDefaultAsync(r => r.Id == request.Id.Value, ct)
                ?? throw new InvalidOperationException("Approval rule not found.");
        }
        else
        {
            entity = new ApprovalRule();
            _db.ApprovalRules.Add(entity);
        }

        entity.TransactionKind = request.TransactionKind;
        entity.BranchId = request.BranchId;
        entity.IsApprovalRequired = request.IsApprovalRequired;
        entity.RequiredLevels = Math.Max(1, request.RequiredLevels);
        entity.AutoApproveBelowAmount = request.AutoApproveBelowAmount;
        entity.ApproverRoleId = request.ApproverRoleId;
        entity.RequireManagerPin = request.RequireManagerPin;
        entity.IsActive = request.IsActive;

        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ApprovalRuleDto>.Ok(new ApprovalRuleDto(
            entity.Id, entity.TransactionKind, entity.BranchId, entity.IsApprovalRequired,
            entity.RequiredLevels, entity.AutoApproveBelowAmount, entity.ApproverRoleId,
            entity.RequireManagerPin, entity.IsActive), "Approval rule saved."));
    }

    [HttpGet("approvals/pending")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ApprovalRecord>>>> GetPendingApprovals(CancellationToken ct)
    {
        var pending = await _db.ApprovalRecords.AsNoTracking()
            .Where(a => a.Status == DocumentApprovalStatus.PendingApproval)
            .OrderByDescending(a => a.Id)
            .ToListAsync(ct);

        return Ok(ApiResponse<IReadOnlyList<ApprovalRecord>>.Ok(pending));
    }

    [HttpPost("approvals/decide")]
    public async Task<ActionResult<ApiResponse<ApprovalRecord>>> Decide([FromBody] ApprovalDecisionRequest request, CancellationToken ct)
    {
        var result = await _approvalService.DecideAsync(request, _tenantContext.UserId ?? 0, ct);
        return Ok(ApiResponse<ApprovalRecord>.Ok(result, "Approval decision recorded."));
    }
}
