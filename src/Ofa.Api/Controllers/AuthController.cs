using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Ofa.Api.Security;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Models;
using Ofa.Common.Security;
using Ofa.Domain.Enums;
using Ofa.Infrastructure;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly MasterDbContext _masterDb;
    private readonly ITenantConnectionResolver _connectionResolver;
    private readonly IEntitlementsService _entitlementsService;
    private readonly JwtTokenService _jwtService;
    private readonly JwtOptions _jwtOptions;
    private readonly TenantResolutionState _tenantState;

    public AuthController(
        MasterDbContext masterDb,
        ITenantConnectionResolver connectionResolver,
        IEntitlementsService entitlementsService,
        JwtTokenService jwtService,
        IOptions<JwtOptions> jwtOptions,
        TenantResolutionState tenantState)
    {
        _masterDb = masterDb;
        _connectionResolver = connectionResolver;
        _entitlementsService = entitlementsService;
        _jwtService = jwtService;
        _jwtOptions = jwtOptions.Value;
        _tenantState = tenantState;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<ApiResponse<AuthSessionDto>>> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var key = request.TenantKey.Trim().ToLowerInvariant();
        if (key == "superadmin")
        {
            if (!string.Equals(request.Username.Trim(), _jwtOptions.SuperAdminUsername, StringComparison.OrdinalIgnoreCase) ||
                request.Password != _jwtOptions.SuperAdminPassword)
            {
                return Unauthorized(ApiResponse<AuthSessionDto>.Fail("Invalid SuperAdmin credentials.", ErrorCodes.Unauthorized));
            }

            var (saToken, saExp) = _jwtService.IssueToken("superadmin", 0, _jwtOptions.SuperAdminUsername, "SUPER_ADMIN", true);
            return Ok(ApiResponse<AuthSessionDto>.Ok(new AuthSessionDto(
                saToken, saExp, Guid.NewGuid().ToString("N"),
                "superadmin", true, 0, _jwtOptions.SuperAdminUsername, "Platform SuperAdmin", "SUPER_ADMIN",
                null, null, [])));
        }

        // Tenant login — resolve connection string from request.TenantKey even when X-Tenant-Key header was omitted
        if (string.IsNullOrWhiteSpace(_tenantState.TenantKey) || !string.Equals(_tenantState.TenantKey, key, StringComparison.OrdinalIgnoreCase))
        {
            _tenantState.TenantKey = key;
            _tenantState.ResolvedConnectionString = await _connectionResolver.ResolveConnectionStringAsync(key, ct);
        }
        else if (string.IsNullOrWhiteSpace(_tenantState.ResolvedConnectionString))
        {
            _tenantState.ResolvedConnectionString = await _connectionResolver.ResolveConnectionStringAsync(key, ct);
        }

        if (string.IsNullOrWhiteSpace(_tenantState.ResolvedConnectionString))
        {
            var tenantRow = await _masterDb.Tenants
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.TenantKey == key, ct);

            if (tenantRow is null)
            {
                return NotFound(ApiResponse<AuthSessionDto>.Fail(
                    $"Tenant '{key}' was not found. Create it first via POST /api/super-admin/tenants.",
                    ErrorCodes.NotFound));
            }

            if (tenantRow.Status == TenantStatus.Provisioning)
            {
                return Conflict(ApiResponse<AuthSessionDto>.Fail(
                    $"Tenant '{key}' is still provisioning. Check GET /api/super-admin/tenants/{tenantRow.Id}/provisioning and retry in a few seconds.",
                    ErrorCodes.ValidationFailed));
            }

            if (tenantRow.Status == TenantStatus.ProvisioningFailed)
            {
                var jobErr = await _masterDb.ProvisioningJobs
                    .AsNoTracking()
                    .Where(j => j.TenantId == tenantRow.Id)
                    .OrderByDescending(j => j.Id)
                    .Select(j => j.ErrorMessage)
                    .FirstOrDefaultAsync(ct);

                return BadRequest(ApiResponse<AuthSessionDto>.Fail(
                    $"Tenant '{key}' provisioning failed: {jobErr ?? "Unknown provisioning error"}",
                    ErrorCodes.ValidationFailed));
            }

            return BadRequest(ApiResponse<AuthSessionDto>.Fail(
                $"Tenant '{key}' is not active (status: {tenantRow.Status}).",
                ErrorCodes.Forbidden));
        }

        var tenantDb = HttpContext.RequestServices.GetRequiredService<TenantDbContext>();

        var user = await tenantDb.Users
            .Include(u => u.Role)
            .Include(u => u.BranchAccesses)
            .FirstOrDefaultAsync(u => u.Username == request.Username.Trim() && u.IsActive, ct);

        if (user is null || !PasswordHasher.Verify(request.Password, user.PasswordHash, user.PasswordSalt))
            return Unauthorized(ApiResponse<AuthSessionDto>.Fail("Invalid username or password.", ErrorCodes.Unauthorized));

        var accessibleBranches = await tenantDb.Branches
            .AsNoTracking()
            .Where(b => b.IsActive && (user.AllBranchAccess || user.BranchAccesses.Any(a => a.BranchId == b.Id)))
            .OrderByDescending(b => b.IsHeadOffice)
            .ThenBy(b => b.Name)
            .Select(b => new BranchSummaryDto(b.Id, b.Code, b.Name, b.IsHeadOffice, b.StateCode))
            .ToListAsync(ct);

        var (token, exp) = _jwtService.IssueToken(key, user.Id, user.Username, user.Role?.Code ?? "USER", false);

        return Ok(ApiResponse<AuthSessionDto>.Ok(new AuthSessionDto(
            token, exp, Guid.NewGuid().ToString("N"),
            key, false, user.Id, user.Username, user.FullName, user.Role?.Code ?? "USER",
            user.DefaultBranchId ?? accessibleBranches.FirstOrDefault()?.Id,
            user.DefaultGodownId,
            accessibleBranches)));
    }

    [HttpGet("entitlements")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<TenantEntitlementsDto>>> GetEntitlements(CancellationToken ct)
    {
        if (_tenantState.IsSuperAdmin || string.IsNullOrWhiteSpace(_tenantState.TenantKey))
        {
            return Ok(ApiResponse<TenantEntitlementsDto>.Ok(new TenantEntitlementsDto(
                "superadmin", 1, new HashSet<string>(), new HashSet<string>(), new Dictionary<string, int>())));
        }

        var dto = await _entitlementsService.GetEntitlementsAsync(_tenantState.TenantKey, ct);
        return Ok(ApiResponse<TenantEntitlementsDto>.Ok(dto));
    }
}
