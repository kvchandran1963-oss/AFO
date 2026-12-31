using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Ofa.Common.Models;
using Ofa.Domain.Entities.Tenant;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Api.Controllers;

[ApiController]
[Route("api/organization")]
[Authorize]
public sealed class OrganizationController : ControllerBase
{
    private readonly TenantDbContext _db;

    public OrganizationController(TenantDbContext db)
    {
        _db = db;
    }

    [HttpGet("company")]
    public async Task<ActionResult<ApiResponse<Company?>>> GetCompany(CancellationToken ct)
        => Ok(ApiResponse<Company?>.Ok(await _db.Companies.AsNoTracking().FirstOrDefaultAsync(ct)));

    [HttpPut("company")]
    public async Task<ActionResult<ApiResponse<Company>>> UpdateCompany([FromBody] Company req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name))
            throw new InvalidOperationException("Company Name is required.");

        var company = await _db.Companies.FirstOrDefaultAsync(ct) ?? throw new InvalidOperationException("Company not found.");
        company.Name = req.Name.Trim();
        company.LegalName = req.LegalName?.Trim();
        company.Gstin = req.Gstin?.Trim().ToUpperInvariant();
        company.Pan = req.Pan?.Trim().ToUpperInvariant();
        company.FssaiNo = req.FssaiNo?.Trim();
        company.StateCode = string.IsNullOrWhiteSpace(req.StateCode) ? "32" : req.StateCode.Trim().PadLeft(2, '0');
        company.AddressLine1 = req.AddressLine1?.Trim();
        company.AddressLine2 = req.AddressLine2?.Trim();
        company.City = req.City?.Trim();
        company.PinCode = req.PinCode?.Trim();
        company.Phone = req.Phone?.Trim();
        company.Email = req.Email?.Trim();
        company.CurrencyCode = string.IsNullOrWhiteSpace(req.CurrencyCode) ? "INR" : req.CurrencyCode.Trim().ToUpperInvariant();
        company.CurrencySymbol = string.IsNullOrWhiteSpace(req.CurrencySymbol) ? "₹" : req.CurrencySymbol.Trim();
        company.TermsAndConditions = req.TermsAndConditions?.Trim();
        company.Declaration = req.Declaration?.Trim();
        company.BankName = req.BankName?.Trim();
        company.AccountNumber = req.AccountNumber?.Trim();
        company.IfscCode = req.IfscCode?.Trim().ToUpperInvariant();

        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<Company>.Ok(company, "Company profile saved."));
    }

    [HttpGet("branches")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<Branch>>>> GetBranches(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<Branch>>.Ok(await _db.Branches.AsNoTracking().OrderBy(b => b.Name).ToListAsync(ct)));

    [HttpPost("branches")]
    public async Task<ActionResult<ApiResponse<Branch>>> SaveBranch([FromBody] Branch branch, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(branch.Code) || string.IsNullOrWhiteSpace(branch.Name))
            throw new InvalidOperationException("Branch Code and Name are required.");

        var normalizedCode = branch.Code.Trim().ToUpperInvariant();
        var duplicate = await _db.Branches.AnyAsync(b => b.Code == normalizedCode && b.Id != branch.Id, ct);
        if (duplicate) throw new InvalidOperationException($"Branch code '{normalizedCode}' already exists.");

        if (branch.Id > 0)
        {
            var existing = await _db.Branches.FirstOrDefaultAsync(b => b.Id == branch.Id, ct)
                ?? throw new InvalidOperationException("Branch not found.");
            existing.Code = normalizedCode;
            existing.Name = branch.Name.Trim();
            existing.IsHeadOffice = branch.IsHeadOffice;
            existing.StateCode = string.IsNullOrWhiteSpace(branch.StateCode) ? "32" : branch.StateCode.Trim().PadLeft(2, '0');
            existing.Gstin = branch.Gstin?.Trim().ToUpperInvariant();
            existing.AddressLine1 = branch.AddressLine1?.Trim();
            existing.AddressLine2 = branch.AddressLine2?.Trim();
            existing.City = branch.City?.Trim();
            existing.PinCode = branch.PinCode?.Trim();
            existing.Phone = branch.Phone?.Trim();
            existing.Email = branch.Email?.Trim();
            existing.IsActive = branch.IsActive;
            await _db.SaveChangesAsync(ct);
            return Ok(ApiResponse<Branch>.Ok(existing, "Branch updated."));
        }

        branch.CompanyId = await _db.Companies.Select(c => c.Id).FirstOrDefaultAsync(ct);
        branch.Code = normalizedCode;
        branch.Name = branch.Name.Trim();
        branch.Gstin = branch.Gstin?.Trim().ToUpperInvariant();
        branch.StateCode = string.IsNullOrWhiteSpace(branch.StateCode) ? "32" : branch.StateCode.Trim().PadLeft(2, '0');
        _db.Branches.Add(branch);
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<Branch>.Ok(branch, "Branch created."));
    }

    [HttpDelete("branches/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteBranch(long id, CancellationToken ct)
    {
        var branch = await _db.Branches.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (branch is null) return NotFound(ApiResponse<object>.Fail("Branch not found.", ErrorCodes.NotFound));
        if (branch.IsHeadOffice) throw new InvalidOperationException("Head Office branch cannot be deleted.");
        branch.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Branch deleted."));
    }

    [HttpGet("godowns")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<Godown>>>> GetGodowns([FromQuery] long? branchId, CancellationToken ct)
    {
        var q = _db.Godowns.AsNoTracking().AsQueryable();
        if (branchId.HasValue) q = q.Where(g => g.BranchId == branchId.Value);
        return Ok(ApiResponse<IReadOnlyList<Godown>>.Ok(await q.OrderBy(g => g.Name).ToListAsync(ct)));
    }

    [HttpPost("godowns")]
    public async Task<ActionResult<ApiResponse<Godown>>> SaveGodown([FromBody] Godown godown, CancellationToken ct)
    {
        if (godown.BranchId <= 0 || string.IsNullOrWhiteSpace(godown.Code) || string.IsNullOrWhiteSpace(godown.Name))
            throw new InvalidOperationException("Branch, Godown Code and Name are required.");

        var code = godown.Code.Trim().ToUpperInvariant();
        if (godown.Id > 0)
        {
            var existing = await _db.Godowns.FirstOrDefaultAsync(g => g.Id == godown.Id, ct)
                ?? throw new InvalidOperationException("Godown not found.");
            existing.BranchId = godown.BranchId;
            existing.ParentGodownId = godown.ParentGodownId;
            existing.Code = code;
            existing.Name = godown.Name.Trim();
            existing.GodownType = string.IsNullOrWhiteSpace(godown.GodownType) ? "Main" : godown.GodownType;
            existing.Address = godown.Address?.Trim();
            existing.ContactPerson = godown.ContactPerson?.Trim();
            existing.ContactPhone = godown.ContactPhone?.Trim();
            existing.IsDefault = godown.IsDefault;
            existing.IsProductionStore = godown.IsProductionStore;
            existing.IsActive = godown.IsActive;
            await _db.SaveChangesAsync(ct);
            return Ok(ApiResponse<Godown>.Ok(existing, "Godown updated."));
        }

        godown.Code = code;
        godown.Name = godown.Name.Trim();
        _db.Godowns.Add(godown);
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<Godown>.Ok(godown, "Godown created."));
    }

    [HttpDelete("godowns/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteGodown(long id, CancellationToken ct)
    {
        var row = await _db.Godowns.FirstOrDefaultAsync(g => g.Id == id, ct);
        if (row is null) return NotFound(ApiResponse<object>.Fail("Godown not found.", ErrorCodes.NotFound));
        if (row.IsDefault) throw new InvalidOperationException("Default Godown cannot be deleted.");
        row.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Godown deleted."));
    }

    [HttpGet("financial-years")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<FinancialYear>>>> GetFinancialYears(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<FinancialYear>>.Ok(await _db.FinancialYears.AsNoTracking().OrderByDescending(f => f.StartDate).ToListAsync(ct)));

    [HttpPost("financial-years")]
    public async Task<ActionResult<ApiResponse<FinancialYear>>> SaveFinancialYear([FromBody] FinancialYear fy, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(fy.Code))
            throw new InvalidOperationException("Financial Year Code is required (e.g. 2026-27).");
        if (fy.EndDate <= fy.StartDate)
            throw new InvalidOperationException("End Date must be after Start Date.");

        var code = fy.Code.Trim().ToUpperInvariant();
        if (fy.IsCurrent)
        {
            var others = await _db.FinancialYears.Where(x => x.IsCurrent && x.Id != fy.Id).ToListAsync(ct);
            foreach (var o in others) o.IsCurrent = false;
        }

        if (fy.Id > 0)
        {
            var existing = await _db.FinancialYears.FirstOrDefaultAsync(f => f.Id == fy.Id, ct)
                ?? throw new InvalidOperationException("Financial Year not found.");
            existing.Code = code;
            existing.StartDate = fy.StartDate;
            existing.EndDate = fy.EndDate;
            existing.IsCurrent = fy.IsCurrent;
            existing.IsClosed = fy.IsClosed;
            existing.InvoicePrefixCode = fy.InvoicePrefixCode?.Trim();
            await _db.SaveChangesAsync(ct);
            return Ok(ApiResponse<FinancialYear>.Ok(existing, "Financial Year updated."));
        }

        fy.Code = code;
        _db.FinancialYears.Add(fy);
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<FinancialYear>.Ok(fy, "Financial Year saved."));
    }
}
