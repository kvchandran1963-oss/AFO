using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Ofa.Common.Models;
using Ofa.Domain.Common;
using Ofa.Domain.Entities.Tenant;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Api.Controllers;

[ApiController]
[Route("api/general-masters")]
[Authorize]
public sealed partial class GeneralMastersController : ControllerBase
{
    private readonly TenantDbContext _db;

    public GeneralMastersController(TenantDbContext db)
    {
        _db = db;
    }

    [GeneratedRegex(@"^[A-Z]{4}0[A-Z0-9]{6}$", RegexOptions.IgnoreCase)]
    private static partial Regex IfscRegex();

    private async Task<ActionResult<ApiResponse<IReadOnlyList<T>>>> ListAsync<T>(IQueryable<T> query, CancellationToken ct) where T : BaseEntity
        => Ok(ApiResponse<IReadOnlyList<T>>.Ok(await query.AsNoTracking().ToListAsync(ct)));

    private async Task<ActionResult<ApiResponse<object>>> SoftDeleteAsync<T>(long id, string label, CancellationToken ct) where T : BaseEntity
    {
        var row = await _db.Set<T>().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return NotFound(ApiResponse<object>.Fail($"{label} not found.", ErrorCodes.NotFound));
        row.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<object>.Ok(new { id }, $"{label} deleted."));
    }

    // --- States ---
    [HttpGet("states")]
    public Task<ActionResult<ApiResponse<IReadOnlyList<StateMaster>>>> GetStates(CancellationToken ct)
        => ListAsync(_db.States.OrderBy(s => s.Code), ct);

    [HttpPost("states")]
    public async Task<ActionResult<ApiResponse<StateMaster>>> UpsertState([FromBody] StateMaster req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Code) || string.IsNullOrWhiteSpace(req.Name))
            throw new InvalidOperationException("State code and name are required.");
        var code = req.Code.Trim().PadLeft(2, '0');
        var name = req.Name.Trim();
        StateMaster entity;
        if (req.Id > 0)
        {
            entity = await _db.States.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("State not found.");
        }
        else
        {
            entity = new StateMaster();
            _db.States.Add(entity);
        }
        entity.Code = code;
        entity.Name = name;
        entity.RegionalName = req.RegionalName?.Trim();
        entity.CountryCode = string.IsNullOrWhiteSpace(req.CountryCode) ? "IN" : req.CountryCode.Trim().ToUpperInvariant();
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<StateMaster>.Ok(entity, "State saved."));
    }

    [HttpDelete("states/{id:long}")]
    public Task<ActionResult<ApiResponse<object>>> DeleteState(long id, CancellationToken ct)
        => SoftDeleteAsync<StateMaster>(id, "State", ct);

    // --- Districts ---
    [HttpGet("districts")]
    public Task<ActionResult<ApiResponse<IReadOnlyList<DistrictMaster>>>> GetDistricts(CancellationToken ct)
        => ListAsync(_db.Districts.OrderBy(d => d.Name), ct);

    [HttpPost("districts")]
    public async Task<ActionResult<ApiResponse<DistrictMaster>>> UpsertDistrict([FromBody] DistrictMaster req, CancellationToken ct)
    {
        if (req.StateId <= 0 || string.IsNullOrWhiteSpace(req.Name))
            throw new InvalidOperationException("State and District Name are required.");
        DistrictMaster entity;
        if (req.Id > 0)
            entity = await _db.Districts.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("District not found.");
        else
        {
            entity = new DistrictMaster();
            _db.Districts.Add(entity);
        }
        entity.StateId = req.StateId;
        entity.Code = string.IsNullOrWhiteSpace(req.Code) ? req.Name.Trim().ToUpperInvariant()[..Math.Min(8, req.Name.Trim().Length)] : req.Code.Trim().ToUpperInvariant();
        entity.Name = req.Name.Trim();
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<DistrictMaster>.Ok(entity, "District saved."));
    }

    [HttpDelete("districts/{id:long}")]
    public Task<ActionResult<ApiResponse<object>>> DeleteDistrict(long id, CancellationToken ct)
        => SoftDeleteAsync<DistrictMaster>(id, "District", ct);

    // --- Areas ---
    [HttpGet("areas")]
    public Task<ActionResult<ApiResponse<IReadOnlyList<AreaMaster>>>> GetAreas(CancellationToken ct)
        => ListAsync(_db.Areas.OrderBy(a => a.Name), ct);

    [HttpPost("areas")]
    public async Task<ActionResult<ApiResponse<AreaMaster>>> UpsertArea([FromBody] AreaMaster req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name))
            throw new InvalidOperationException("Area Name is required.");
        var name = req.Name.Trim();
        var duplicate = await _db.Areas.AnyAsync(a => a.Name == name && a.Id != req.Id, ct);
        if (duplicate) throw new InvalidOperationException($"Area '{name}' already exists.");

        AreaMaster entity;
        if (req.Id > 0)
            entity = await _db.Areas.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Area not found.");
        else
        {
            entity = new AreaMaster();
            _db.Areas.Add(entity);
        }
        entity.Code = string.IsNullOrWhiteSpace(req.Code) ? $"AREA-{DateTime.UtcNow:HHmmss}" : req.Code.Trim().ToUpperInvariant();
        entity.Name = name;
        entity.RegionalName = req.RegionalName?.Trim();
        entity.Description = req.Description?.Trim();
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<AreaMaster>.Ok(entity, "Area saved."));
    }

    [HttpDelete("areas/{id:long}")]
    public Task<ActionResult<ApiResponse<object>>> DeleteArea(long id, CancellationToken ct)
        => SoftDeleteAsync<AreaMaster>(id, "Area", ct);

    // --- Routes ---
    [HttpGet("routes")]
    public Task<ActionResult<ApiResponse<IReadOnlyList<RouteMaster>>>> GetRoutes(CancellationToken ct)
        => ListAsync(_db.Routes.OrderBy(r => r.Name), ct);

    [HttpPost("routes")]
    public async Task<ActionResult<ApiResponse<RouteMaster>>> UpsertRoute([FromBody] RouteMaster req, CancellationToken ct)
    {
        if (req.AreaId <= 0 || string.IsNullOrWhiteSpace(req.Name))
            throw new InvalidOperationException("Area and Route Name are required.");
        var name = req.Name.Trim();
        var duplicate = await _db.Routes.AnyAsync(r => r.Name == name && r.Id != req.Id, ct);
        if (duplicate) throw new InvalidOperationException($"Route '{name}' already exists.");

        RouteMaster entity;
        if (req.Id > 0)
            entity = await _db.Routes.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Route not found.");
        else
        {
            entity = new RouteMaster();
            _db.Routes.Add(entity);
        }
        entity.AreaId = req.AreaId;
        entity.Code = string.IsNullOrWhiteSpace(req.Code) ? $"RTE-{DateTime.UtcNow:HHmmss}" : req.Code.Trim().ToUpperInvariant();
        entity.Name = name;
        entity.RegionalName = req.RegionalName?.Trim();
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<RouteMaster>.Ok(entity, "Route saved."));
    }

    [HttpDelete("routes/{id:long}")]
    public Task<ActionResult<ApiResponse<object>>> DeleteRoute(long id, CancellationToken ct)
        => SoftDeleteAsync<RouteMaster>(id, "Route", ct);

    // --- Customer Types ---
    [HttpGet("customer-types")]
    public Task<ActionResult<ApiResponse<IReadOnlyList<CustomerTypeMaster>>>> GetCustomerTypes(CancellationToken ct)
        => ListAsync(_db.CustomerTypes.OrderBy(c => c.Name), ct);

    [HttpPost("customer-types")]
    public async Task<ActionResult<ApiResponse<CustomerTypeMaster>>> UpsertCustomerType([FromBody] CustomerTypeMaster req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name))
            throw new InvalidOperationException("Customer Type Name is required.");
        CustomerTypeMaster entity;
        if (req.Id > 0)
            entity = await _db.CustomerTypes.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Customer Type not found.");
        else
        {
            entity = new CustomerTypeMaster();
            _db.CustomerTypes.Add(entity);
        }
        entity.Code = string.IsNullOrWhiteSpace(req.Code) ? req.Name.Trim().ToUpperInvariant()[..Math.Min(12, req.Name.Trim().Length)] : req.Code.Trim().ToUpperInvariant();
        entity.Name = req.Name.Trim();
        entity.Description = req.Description?.Trim();
        entity.DefaultDiscountPercent = req.DefaultDiscountPercent;
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<CustomerTypeMaster>.Ok(entity, "Customer Type saved."));
    }

    [HttpDelete("customer-types/{id:long}")]
    public Task<ActionResult<ApiResponse<object>>> DeleteCustomerType(long id, CancellationToken ct)
        => SoftDeleteAsync<CustomerTypeMaster>(id, "Customer Type", ct);

    // --- Sales Agents / Reference / Salesmen (Auto-Linked Ledger) ---
    [HttpGet("agents")]
    public Task<ActionResult<ApiResponse<IReadOnlyList<SalesAgent>>>> GetAgents(CancellationToken ct)
        => ListAsync(_db.SalesAgents.OrderBy(a => a.Name), ct);

    [HttpPost("agents")]
    public async Task<ActionResult<ApiResponse<SalesAgent>>> UpsertAgent([FromBody] SalesAgent req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name))
            throw new InvalidOperationException("Agent / Salesman Name is required.");
        if (req.CommissionPercent < 0 || req.CommissionPercent > 100)
            throw new InvalidOperationException("Commission percentage must be between 0 and 100.");

        SalesAgent entity;
        if (req.Id > 0)
        {
            entity = await _db.SalesAgents.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Agent not found.");
        }
        else
        {
            var groupId = await _db.LedgerGroups
                .Where(g => g.Code == "IND_EXP" || g.Code == "CREDITORS")
                .Select(g => g.Id)
                .FirstOrDefaultAsync(ct);
            var codeStr = string.IsNullOrWhiteSpace(req.Code) ? $"AGT-{DateTime.UtcNow:HHmmss}" : req.Code.Trim().ToUpperInvariant();
            var ledger = new Ledger
            {
                LedgerGroupId = groupId,
                Code = $"AGT-{codeStr}",
                Name = $"{req.Name.Trim()} ({req.AgentType})"
            };
            _db.Ledgers.Add(ledger);
            await _db.SaveChangesAsync(ct);

            entity = new SalesAgent { LedgerId = ledger.Id, Code = codeStr };
            _db.SalesAgents.Add(entity);
        }

        if (!string.IsNullOrWhiteSpace(req.Code)) entity.Code = req.Code.Trim().ToUpperInvariant();
        entity.Name = req.Name.Trim();
        entity.RegionalName = req.RegionalName?.Trim();
        entity.AgentType = string.IsNullOrWhiteSpace(req.AgentType) ? "Agent" : req.AgentType.Trim();
        entity.Phone = req.Phone?.Trim();
        entity.Email = req.Email?.Trim();
        entity.Address = req.Address?.Trim();
        entity.IsPercentage = req.IsPercentage;
        entity.CommissionPercent = req.CommissionPercent;
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<SalesAgent>.Ok(entity, "Agent / Salesman saved."));
    }

    [HttpDelete("agents/{id:long}")]
    public Task<ActionResult<ApiResponse<object>>> DeleteAgent(long id, CancellationToken ct)
        => SoftDeleteAsync<SalesAgent>(id, "Agent", ct);

    // --- Currencies ---
    [HttpGet("currencies")]
    public Task<ActionResult<ApiResponse<IReadOnlyList<CurrencyMaster>>>> GetCurrencies(CancellationToken ct)
        => ListAsync(_db.Currencies.OrderByDescending(c => c.IsBaseCurrency).ThenBy(c => c.Code), ct);

    [HttpPost("currencies")]
    public async Task<ActionResult<ApiResponse<CurrencyMaster>>> UpsertCurrency([FromBody] CurrencyMaster req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Code) || string.IsNullOrWhiteSpace(req.Name) || string.IsNullOrWhiteSpace(req.Symbol))
            throw new InvalidOperationException("Currency Code, Name and Symbol are required.");
        if (req.ExchangeRate <= 0)
            throw new InvalidOperationException("Exchange Rate must be greater than zero.");

        CurrencyMaster entity;
        if (req.Id > 0)
            entity = await _db.Currencies.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Currency not found.");
        else
        {
            entity = new CurrencyMaster();
            _db.Currencies.Add(entity);
        }
        entity.Code = req.Code.Trim().ToUpperInvariant();
        entity.Name = req.Name.Trim();
        entity.RegionalName = req.RegionalName?.Trim();
        entity.Symbol = req.Symbol.Trim();
        entity.ExchangeRate = req.ExchangeRate;
        entity.MajorUnit = req.MajorUnit?.Trim();
        entity.MinorUnit = req.MinorUnit?.Trim();
        entity.IsBaseCurrency = req.IsBaseCurrency;
        entity.IsTaxApplicable = req.IsTaxApplicable;
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<CurrencyMaster>.Ok(entity, "Currency saved."));
    }

    [HttpDelete("currencies/{id:long}")]
    public Task<ActionResult<ApiResponse<object>>> DeleteCurrency(long id, CancellationToken ct)
        => SoftDeleteAsync<CurrencyMaster>(id, "Currency", ct);

    // --- Banks (Auto-Linked Bank Ledger) ---
    [HttpGet("banks")]
    public Task<ActionResult<ApiResponse<IReadOnlyList<BankMaster>>>> GetBanks(CancellationToken ct)
        => ListAsync(_db.Banks.OrderBy(b => b.BankName), ct);

    [HttpPost("banks")]
    public async Task<ActionResult<ApiResponse<BankMaster>>> UpsertBank([FromBody] BankMaster req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.BankName) || string.IsNullOrWhiteSpace(req.AccountNumber) || string.IsNullOrWhiteSpace(req.IfscCode))
            throw new InvalidOperationException("Bank Name, Account Number, and IFSC Code are required.");
        if (!IfscRegex().IsMatch(req.IfscCode.Trim()))
            throw new InvalidOperationException("Invalid IFSC Code format (expected 11 chars e.g. SBIN0001234).");

        BankMaster entity;
        if (req.Id > 0)
        {
            entity = await _db.Banks.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Bank not found.");
        }
        else
        {
            var bankGroupId = await _db.LedgerGroups.Where(g => g.Code == "BANK").Select(g => g.Id).FirstOrDefaultAsync(ct);
            var codeStr = string.IsNullOrWhiteSpace(req.Code) ? $"BNK-{DateTime.UtcNow:HHmmss}" : req.Code.Trim().ToUpperInvariant();
            var ledger = new Ledger
            {
                LedgerGroupId = bankGroupId,
                Code = codeStr,
                Name = $"{req.BankName.Trim()} ({req.AccountNumber.Trim()[^Math.Min(4, req.AccountNumber.Trim().Length)..]})"
            };
            _db.Ledgers.Add(ledger);
            await _db.SaveChangesAsync(ct);

            entity = new BankMaster { LedgerId = ledger.Id, Code = codeStr };
            _db.Banks.Add(entity);
        }

        if (!string.IsNullOrWhiteSpace(req.Code)) entity.Code = req.Code.Trim().ToUpperInvariant();
        entity.BankName = req.BankName.Trim();
        entity.BranchName = req.BranchName?.Trim();
        entity.AccountNumber = req.AccountNumber.Trim();
        entity.IfscCode = req.IfscCode.Trim().ToUpperInvariant();
        entity.Address = req.Address?.Trim();
        entity.Phone = req.Phone?.Trim();
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<BankMaster>.Ok(entity, "Bank saved & linked to Ledger."));
    }

    [HttpDelete("banks/{id:long}")]
    public Task<ActionResult<ApiResponse<object>>> DeleteBank(long id, CancellationToken ct)
        => SoftDeleteAsync<BankMaster>(id, "Bank", ct);

    // --- Drivers & Vehicles ---
    [HttpGet("drivers")]
    public Task<ActionResult<ApiResponse<IReadOnlyList<DriverMaster>>>> GetDrivers(CancellationToken ct)
        => ListAsync(_db.Drivers.OrderBy(d => d.Name), ct);

    [HttpPost("drivers")]
    public async Task<ActionResult<ApiResponse<DriverMaster>>> UpsertDriver([FromBody] DriverMaster req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) throw new InvalidOperationException("Driver Name is required.");
        var entity = req.Id > 0
            ? await _db.Drivers.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Driver not found.")
            : new DriverMaster();
        if (req.Id == 0) _db.Drivers.Add(entity);

        entity.Code = string.IsNullOrWhiteSpace(req.Code) ? $"DRV-{DateTime.UtcNow:HHmmss}" : req.Code.Trim().ToUpperInvariant();
        entity.Name = req.Name.Trim();
        entity.LicenseNo = req.LicenseNo?.Trim().ToUpperInvariant();
        entity.Phone = req.Phone?.Trim();
        entity.Address = req.Address?.Trim();
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<DriverMaster>.Ok(entity, "Driver saved."));
    }

    [HttpDelete("drivers/{id:long}")]
    public Task<ActionResult<ApiResponse<object>>> DeleteDriver(long id, CancellationToken ct)
        => SoftDeleteAsync<DriverMaster>(id, "Driver", ct);

    [HttpGet("vehicles")]
    public Task<ActionResult<ApiResponse<IReadOnlyList<VehicleMaster>>>> GetVehicles(CancellationToken ct)
        => ListAsync(_db.Vehicles.OrderBy(v => v.VehicleNumber), ct);

    [HttpPost("vehicles")]
    public async Task<ActionResult<ApiResponse<VehicleMaster>>> UpsertVehicle([FromBody] VehicleMaster req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.VehicleNumber)) throw new InvalidOperationException("Vehicle Number is required.");
        var entity = req.Id > 0
            ? await _db.Vehicles.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Vehicle not found.")
            : new VehicleMaster();
        if (req.Id == 0) _db.Vehicles.Add(entity);

        entity.VehicleNumber = req.VehicleNumber.Trim().ToUpperInvariant();
        entity.VehicleType = string.IsNullOrWhiteSpace(req.VehicleType) ? "Delivery Van" : req.VehicleType.Trim();
        entity.Brand = req.Brand?.Trim();
        entity.Model = req.Model?.Trim();
        entity.DriverId = req.DriverId;
        entity.CustomerId = req.CustomerId;
        entity.InsuranceExpiry = req.InsuranceExpiry;
        entity.PermitExpiry = req.PermitExpiry;
        entity.LastOdometerKm = req.LastOdometerKm;
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<VehicleMaster>.Ok(entity, "Vehicle saved."));
    }

    [HttpDelete("vehicles/{id:long}")]
    public Task<ActionResult<ApiResponse<object>>> DeleteVehicle(long id, CancellationToken ct)
        => SoftDeleteAsync<VehicleMaster>(id, "Vehicle", ct);

    // --- Coupons & Loyalty Points ---
    [HttpGet("coupons")]
    public Task<ActionResult<ApiResponse<IReadOnlyList<CouponMaster>>>> GetCoupons(CancellationToken ct)
        => ListAsync(_db.Coupons.OrderByDescending(c => c.Id), ct);

    [HttpPost("coupons")]
    public async Task<ActionResult<ApiResponse<CouponMaster>>> UpsertCoupon([FromBody] CouponMaster req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Code) || string.IsNullOrWhiteSpace(req.Name))
            throw new InvalidOperationException("Coupon Code and Name are required.");
        if (req.ValidFrom.HasValue && req.ValidTo.HasValue && req.ValidTo < req.ValidFrom)
            throw new InvalidOperationException("Valid To date cannot be before Valid From date.");

        var entity = req.Id > 0
            ? await _db.Coupons.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Coupon not found.")
            : new CouponMaster();
        if (req.Id == 0) _db.Coupons.Add(entity);

        entity.Code = req.Code.Trim().ToUpperInvariant();
        entity.Name = req.Name.Trim();
        entity.ValidFrom = req.ValidFrom;
        entity.ValidTo = req.ValidTo;
        entity.DiscountPercent = req.DiscountPercent;
        entity.DiscountAmount = req.DiscountAmount;
        entity.MinimumBillAmount = req.MinimumBillAmount;
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<CouponMaster>.Ok(entity, "Coupon saved."));
    }

    [HttpDelete("coupons/{id:long}")]
    public Task<ActionResult<ApiResponse<object>>> DeleteCoupon(long id, CancellationToken ct)
        => SoftDeleteAsync<CouponMaster>(id, "Coupon", ct);

    [HttpGet("loyalty-settings")]
    public async Task<ActionResult<ApiResponse<LoyaltyPointSetting>>> GetLoyaltySetting(CancellationToken ct)
    {
        var row = await _db.LoyaltyPointSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new LoyaltyPointSetting();
        return Ok(ApiResponse<LoyaltyPointSetting>.Ok(row));
    }

    [HttpPost("loyalty-settings")]
    public async Task<ActionResult<ApiResponse<LoyaltyPointSetting>>> SaveLoyaltySetting([FromBody] LoyaltyPointSetting req, CancellationToken ct)
    {
        var entity = await _db.LoyaltyPointSettings.FirstOrDefaultAsync(ct) ?? new LoyaltyPointSetting();
        if (entity.Id == 0) _db.LoyaltyPointSettings.Add(entity);
        entity.MinPointsToRedeem = req.MinPointsToRedeem;
        entity.OneCurrencyEquivalentPoints = req.OneCurrencyEquivalentPoints;
        entity.OnePointEquivalentCurrency = req.OnePointEquivalentCurrency;
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<LoyaltyPointSetting>.Ok(entity, "Loyalty point rules saved."));
    }

    // --- POS Terminal Devices & Printers ---
    [HttpGet("pos-devices")]
    public Task<ActionResult<ApiResponse<IReadOnlyList<PosTerminalDevice>>>> GetPosDevices(CancellationToken ct)
        => ListAsync(_db.PosTerminalDevices.OrderBy(d => d.Name), ct);

    [HttpPost("pos-devices")]
    public async Task<ActionResult<ApiResponse<PosTerminalDevice>>> UpsertPosDevice([FromBody] PosTerminalDevice req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name) || string.IsNullOrWhiteSpace(req.DeviceNumber))
            throw new InvalidOperationException("Device Name and Device Number are required.");
        var entity = req.Id > 0
            ? await _db.PosTerminalDevices.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Device not found.")
            : new PosTerminalDevice();
        if (req.Id == 0) _db.PosTerminalDevices.Add(entity);

        entity.Code = string.IsNullOrWhiteSpace(req.Code) ? req.DeviceNumber.Trim().ToUpperInvariant() : req.Code.Trim().ToUpperInvariant();
        entity.Name = req.Name.Trim();
        entity.DeviceNumber = req.DeviceNumber.Trim();
        entity.BranchId = req.BranchId > 0 ? req.BranchId : 1;
        entity.GodownId = req.GodownId > 0 ? req.GodownId : 1;
        entity.AllowRateEdit = req.AllowRateEdit;
        entity.AllowNegativeStock = req.AllowNegativeStock;
        entity.RateTier = string.IsNullOrWhiteSpace(req.RateTier) ? "SalesRate" : req.RateTier;
        entity.CustomerScope = string.IsNullOrWhiteSpace(req.CustomerScope) ? "All" : req.CustomerScope;
        entity.BrandScope = string.IsNullOrWhiteSpace(req.BrandScope) ? "All" : req.BrandScope;
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<PosTerminalDevice>.Ok(entity, "POS device saved."));
    }

    [HttpDelete("pos-devices/{id:long}")]
    public Task<ActionResult<ApiResponse<object>>> DeletePosDevice(long id, CancellationToken ct)
        => SoftDeleteAsync<PosTerminalDevice>(id, "Device", ct);

    [HttpGet("printers")]
    public Task<ActionResult<ApiResponse<IReadOnlyList<PrinterConfig>>>> GetPrinters(CancellationToken ct)
        => ListAsync(_db.PrinterConfigs.OrderBy(p => p.Name), ct);

    [HttpPost("printers")]
    public async Task<ActionResult<ApiResponse<PrinterConfig>>> UpsertPrinter([FromBody] PrinterConfig req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) throw new InvalidOperationException("Printer Name is required.");
        var entity = req.Id > 0
            ? await _db.PrinterConfigs.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Printer not found.")
            : new PrinterConfig();
        if (req.Id == 0) _db.PrinterConfigs.Add(entity);

        entity.Code = string.IsNullOrWhiteSpace(req.Code) ? $"PRN-{DateTime.UtcNow:HHmmss}" : req.Code.Trim().ToUpperInvariant();
        entity.Name = req.Name.Trim();
        entity.PrinterType = string.IsNullOrWhiteSpace(req.PrinterType) ? "Thermal" : req.PrinterType;
        entity.ConnectionName = req.ConnectionName?.Trim();
        entity.PaperWidthMm = req.PaperWidthMm <= 0 ? 80 : req.PaperWidthMm;
        entity.IsDefault = req.IsDefault;
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<PrinterConfig>.Ok(entity, "Printer saved."));
    }

    [HttpDelete("printers/{id:long}")]
    public Task<ActionResult<ApiResponse<object>>> DeletePrinter(long id, CancellationToken ct)
        => SoftDeleteAsync<PrinterConfig>(id, "Printer", ct);

    // --- Analytics Centres ---
    [HttpGet("analytics-centres")]
    public Task<ActionResult<ApiResponse<IReadOnlyList<AnalyticsCentre>>>> GetAnalyticsCentres(CancellationToken ct)
        => ListAsync(_db.AnalyticsCentres.OrderBy(a => a.Name), ct);

    [HttpPost("analytics-centres")]
    public async Task<ActionResult<ApiResponse<AnalyticsCentre>>> UpsertAnalyticsCentre([FromBody] AnalyticsCentre req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) throw new InvalidOperationException("Analytics Centre Name is required.");
        var entity = req.Id > 0
            ? await _db.AnalyticsCentres.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Analytics Centre not found.")
            : new AnalyticsCentre();
        if (req.Id == 0) _db.AnalyticsCentres.Add(entity);

        entity.Code = string.IsNullOrWhiteSpace(req.Code) ? $"AN-{DateTime.UtcNow:HHmmss}" : req.Code.Trim().ToUpperInvariant();
        entity.Name = req.Name.Trim();
        entity.RegionalName = req.RegionalName?.Trim();
        entity.ParentAnalyticsId = req.ParentAnalyticsId;
        entity.Description = req.Description?.Trim();
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<AnalyticsCentre>.Ok(entity, "Analytics Centre saved."));
    }

    [HttpDelete("analytics-centres/{id:long}")]
    public Task<ActionResult<ApiResponse<object>>> DeleteAnalyticsCentre(long id, CancellationToken ct)
        => SoftDeleteAsync<AnalyticsCentre>(id, "Analytics Centre", ct);
}
