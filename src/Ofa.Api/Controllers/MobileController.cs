using System.Text;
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

public sealed record MobileRegisterDeviceRequest(string DeviceId, string? DeviceName, string? Platform, string? AppVersion);

public sealed record MobileCustomerRequest(
    string? ClientOfflineId,
    string DeviceId,
    string? Code,
    string Name,
    string? Phone,
    string? Gstin,
    string? StateCode,
    string? AddressLine1,
    string? City,
    long? AreaId,
    long? RouteId,
    double? Latitude,
    double? Longitude);

public sealed record MobileLineDto(
    long ItemId,
    decimal Quantity,
    decimal FreeQuantity,
    decimal UnitPrice,
    decimal DiscountPercent,
    string? BatchNo = null,
    string? SerialOrChassisNo = null,
    string? ExtraDetails = null);

public sealed record MobileSalesOrderRequest(
    string? ClientOfflineId,
    string DeviceId,
    DateOnly OrderDate,
    long CustomerId,
    string PaymentMode,
    string? Notes,
    double? Latitude,
    double? Longitude,
    List<MobileLineDto> Lines);

public sealed record MobileSalesRequest(
    string? ClientOfflineId,
    string DeviceId,
    bool IsReturn,
    DateOnly InvoiceDate,
    long CustomerId,
    string PaymentMode,
    decimal CashAmount,
    decimal BankAmount,
    decimal CreditAmount,
    string? Narration,
    double? Latitude,
    double? Longitude,
    List<MobileLineDto> Lines);

public sealed record MobileReceiptRequest(
    string? ClientOfflineId,
    string DeviceId,
    DateOnly ReceiptDate,
    long CustomerId,
    string PaymentMode, // Cash | Bank | UPI | Cheque
    long? BankOrCashLedgerId,
    decimal Amount,
    string? ReferenceNumber,
    string? Narration,
    double? Latitude,
    double? Longitude);

public sealed record MobileLocationPingRequest(
    string DeviceId,
    double Latitude,
    double Longitude,
    string ActivityType,
    long? CustomerId,
    string? ReferenceNumber,
    string? Notes,
    int? BatteryPercent,
    DateTime? CapturedAtUtc);

public sealed record MobileOfflineBatchRequest(
    string DeviceId,
    List<MobileCustomerRequest>? Customers,
    List<MobileSalesOrderRequest>? Orders,
    List<MobileSalesRequest>? Sales,
    List<MobileReceiptRequest>? Receipts);

[ApiController]
[Route("api/mobile")]
[Authorize]
public sealed class MobileController : ControllerBase
{
    private readonly TenantDbContext _db;
    private readonly ITransactionService _txService;
    private readonly ITenantContext _tenantContext;
    private readonly ISettingsService _settingsService;

    public MobileController(
        TenantDbContext db,
        ITransactionService txService,
        ITenantContext tenantContext,
        ISettingsService settingsService)
    {
        _db = db;
        _txService = txService;
        _tenantContext = tenantContext;
        _settingsService = settingsService;
    }

    // ---------------- 1. DEVICE REGISTRATION & CONFIG ----------------
    [HttpPost("register-device")]
    public async Task<ActionResult<ApiResponse<object>>> RegisterDevice([FromBody] MobileRegisterDeviceRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.DeviceId))
            throw new InvalidOperationException("DeviceId is required.");

        var devId = req.DeviceId.Trim();
        var device = await _db.PosTerminalDevices.FirstOrDefaultAsync(d => d.DeviceNumber == devId, ct);
        if (device is null)
        {
            var defBranch = await _db.Branches.Select(b => b.Id).FirstOrDefaultAsync(ct);
            var defGodown = await _db.Godowns.Select(g => g.Id).FirstOrDefaultAsync(ct);
            device = new PosTerminalDevice
            {
                Code = $"MOB-{DateTime.UtcNow.Ticks % 100000:D5}",
                Name = string.IsNullOrWhiteSpace(req.DeviceName) ? $"Mobile {devId[..Math.Min(8, devId.Length)]}" : req.DeviceName.Trim(),
                DeviceNumber = devId,
                BranchId = defBranch > 0 ? defBranch : 1,
                GodownId = defGodown > 0 ? defGodown : 1,
                AssignedUserId = _tenantContext.UserId,
                Platform = req.Platform,
                AppVersion = req.AppVersion,
                LastSyncAtUtc = DateTime.UtcNow,
                IsActive = true
            };
            _db.PosTerminalDevices.Add(device);
        }
        else
        {
            device.Platform = req.Platform ?? device.Platform;
            device.AppVersion = req.AppVersion ?? device.AppVersion;
            device.LastSyncAtUtc = DateTime.UtcNow;
        }
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<object>.Ok(device, "Mobile device registered."));
    }

    [HttpGet("config")]
    public async Task<ActionResult<ApiResponse<object>>> GetDeviceConfig([FromQuery] string deviceId, CancellationToken ct)
    {
        var device = await ResolveDeviceAsync(deviceId, ct);
        var docTypes = await _db.DocumentTypes.AsNoTracking().Where(d => d.IsActive).ToListAsync(ct);
        var godowns = await _db.Godowns.AsNoTracking().Where(g => g.IsActive).ToListAsync(ct);
        var settings = await _db.SettingEntries.AsNoTracking().Where(s => s.BranchId == null).ToDictionaryAsync(s => s.Key, s => s.ValueJson, ct);

        return Ok(ApiResponse<object>.Ok(new
        {
            device,
            userId = _tenantContext.UserId,
            docTypes,
            godowns,
            settings
        }));
    }

    // ---------------- 2. SCOPED OFFLINE / ONLINE MASTER SYNC ----------------
    [HttpGet("sync")]
    public async Task<ActionResult<ApiResponse<object>>> ScopedSync([FromQuery] string deviceId, [FromQuery] long sinceVersion = 0, CancellationToken ct = default)
    {
        var device = await ResolveDeviceAsync(deviceId, ct);
        var userId = _tenantContext.UserId ?? 0;

        // Scoped Items (by Category, Brand, or Preferred Supplier)
        var itemQuery = _db.Items.AsNoTracking().Where(i => i.IsActive && i.SyncVersion > sinceVersion);
        if (device.ItemScope == "ByCategory" && !string.IsNullOrWhiteSpace(device.AllocatedCategoryIds))
        {
            var catIds = ParseIds(device.AllocatedCategoryIds);
            itemQuery = itemQuery.Where(i => catIds.Contains(i.CategoryId));
        }
        else if (device.ItemScope == "ByBrand" && !string.IsNullOrWhiteSpace(device.AllocatedBrandIds))
        {
            var brandIds = ParseIds(device.AllocatedBrandIds);
            itemQuery = itemQuery.Where(i => i.BrandId.HasValue && brandIds.Contains(i.BrandId.Value));
        }
        else if (device.ItemScope == "BySupplier" && !string.IsNullOrWhiteSpace(device.AllocatedSupplierIds))
        {
            var supIds = ParseIds(device.AllocatedSupplierIds);
            itemQuery = itemQuery.Where(i => i.PreferredSupplierId.HasValue && supIds.Contains(i.PreferredSupplierId.Value));
        }

        var items = await itemQuery.OrderBy(i => i.Name).ToListAsync(ct);
        var itemIds = items.Select(i => i.Id).ToList();
        var stockList = await _db.ItemStockBalances.AsNoTracking()
            .Where(s => s.GodownId == device.GodownId && itemIds.Contains(s.ItemId))
            .ToListAsync(ct);

        var stockByItem = stockList.GroupBy(s => s.ItemId).ToDictionary(g => g.Key, g => g.Sum(x => x.AvailableQuantity));
        var projectedItems = items.Select(i => new
        {
            i.Id,
            i.Code,
            i.Name,
            i.RegionalName,
            i.Barcode,
            i.HsnCode,
            i.CategoryId,
            i.BrandId,
            i.BaseUnitId,
            i.TaxMasterId,
            purchaseRate = device.CanViewPurchaseRate ? i.PurchaseRate : 0m,
            i.SalesRate,
            i.WholesaleRate,
            i.SpecialRate,
            i.MinimumRate,
            i.Mrp,
            i.TrackBatch,
            i.TrackExpiry,
            i.ProfileAttributesJson,
            i.SyncVersion,
            godownStock = stockByItem.GetValueOrDefault(i.Id, 0m)
        }).ToList();

        // Scoped Customers (All | Own | Allocated Area/Route)
        var custQuery = _db.Customers.AsNoTracking().Where(c => c.IsActive);
        if (device.CustomerScope == "Own" && userId > 0)
        {
            custQuery = custQuery.Where(c => c.SalesmanId == userId || c.AgentId == userId);
        }
        else if (device.CustomerScope == "Allocated")
        {
            var areaIds = ParseIds(device.AllocatedAreaIds);
            var routeIds = ParseIds(device.AllocatedRouteIds);
            if (areaIds.Count > 0 || routeIds.Count > 0)
                custQuery = custQuery.Where(c => (c.AreaId.HasValue && areaIds.Contains(c.AreaId.Value)) || (c.RouteId.HasValue && routeIds.Contains(c.RouteId.Value)));
        }
        var customers = await custQuery.OrderBy(c => c.Name).ToListAsync(ct);

        var taxes = await _db.TaxMasters.AsNoTracking().Where(t => t.IsActive).ToListAsync(ct);
        var units = await _db.UnitsOfMeasure.AsNoTracking().Where(u => u.IsActive).ToListAsync(ct);
        var categories = await _db.ItemCategories.AsNoTracking().Where(c => c.IsActive).ToListAsync(ct);
        var brands = await _db.Brands.AsNoTracking().Where(b => b.IsActive).ToListAsync(ct);
        var areas = await _db.Areas.AsNoTracking().ToListAsync(ct);
        var routes = await _db.Routes.AsNoTracking().ToListAsync(ct);
        var maxItemVer = items.Count > 0 ? items.Max(i => i.SyncVersion) : sinceVersion;

        device.LastSyncAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        return Ok(ApiResponse<object>.Ok(new
        {
            syncedAtUtc = DateTime.UtcNow,
            latestVersion = maxItemVer,
            items = projectedItems,
            customers,
            taxes,
            units,
            categories,
            brands,
            areas,
            routes
        }));
    }

    // ---------------- 3. CUSTOMERS, ORDERS, SALES, RETURNS & RECEIPTS ----------------
    [HttpPost("customers")]
    public async Task<ActionResult<ApiResponse<object>>> CreateCustomer([FromBody] MobileCustomerRequest req, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(req.ClientOfflineId))
        {
            var dup = await _db.MobileIdempotencyRecords.AsNoTracking().FirstOrDefaultAsync(x => x.ClientOfflineId == req.ClientOfflineId && x.EntityKind == "Customer", ct);
            if (dup is not null) return Ok(ApiResponse<object>.Ok(new { id = dup.CreatedEntityId, code = dup.CreatedDocumentNumber, deduplicated = true }));
        }

        var device = await ResolveDeviceAsync(req.DeviceId, ct);
        var code = string.IsNullOrWhiteSpace(req.Code) ? $"MOB-C-{DateTime.UtcNow.Ticks % 100000:D5}" : req.Code.Trim();
        var cust = new Customer
        {
            BranchId = device.BranchId,
            Code = code,
            Name = req.Name.Trim(),
            Phone = req.Phone?.Trim(),
            Gstin = req.Gstin?.Trim(),
            StateCode = string.IsNullOrWhiteSpace(req.StateCode) ? "32" : req.StateCode.Trim(),
            AddressLine1 = req.AddressLine1?.Trim(),
            City = req.City?.Trim(),
            AreaId = req.AreaId,
            RouteId = req.RouteId,
            SalesmanId = _tenantContext.UserId,
            PriceTier = device.RateTier,
            IsActive = true
        };
        _db.Customers.Add(cust);
        await _db.SaveChangesAsync(ct);

        await RecordIdempotencyAndGpsAsync(req.ClientOfflineId, "Customer", cust.Id, cust.Code, device.DeviceNumber, "Visit", cust.Id, req.Latitude, req.Longitude, $"Created customer {cust.Name}", ct);
        return Ok(ApiResponse<object>.Ok(cust, "Customer created from mobile."));
    }

    [HttpPost("sales-orders")]
    public async Task<ActionResult<ApiResponse<object>>> CreateSalesOrder([FromBody] MobileSalesOrderRequest req, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(req.ClientOfflineId))
        {
            var dup = await _db.MobileIdempotencyRecords.AsNoTracking().FirstOrDefaultAsync(x => x.ClientOfflineId == req.ClientOfflineId && x.EntityKind == "Order", ct);
            if (dup is not null) return Ok(ApiResponse<object>.Ok(new { id = dup.CreatedEntityId, orderNumber = dup.CreatedDocumentNumber, deduplicated = true }));
        }

        var device = await ResolveDeviceAsync(req.DeviceId, ct);
        var docTypeId = device.DefaultOrderDocTypeId ?? await _db.DocumentTypes.Where(d => d.TransactionKind == DocumentTransactionKind.SalesOrder).Select(d => d.Id).FirstOrDefaultAsync(ct);
        if (docTypeId == 0) docTypeId = 1;
        var fyId = await CurrentFyIdAsync(ct);

        var order = await _txService.CreateSalesOrderAsync(new CreateSalesOrderRequest(
            device.BranchId, docTypeId, fyId, req.OrderDate, null, req.CustomerId, device.GodownId,
            req.Lines.Select(l => new SalesOrderLineInput(l.ItemId, l.Quantity, l.UnitPrice, Math.Min(l.DiscountPercent, device.MaxDiscountPercent))).ToList(),
            req.Notes ?? $"Mobile Order ({device.DeviceNumber})",
            PaymentMode: req.PaymentMode),
            _tenantContext.UserId ?? 0, ct);

        await RecordIdempotencyAndGpsAsync(req.ClientOfflineId, "Order", order.Id, order.OrderNumber, device.DeviceNumber, "Visit", req.CustomerId, req.Latitude, req.Longitude, $"Order {order.OrderNumber}", ct);
        return Ok(ApiResponse<object>.Ok(order, "Mobile sales order saved."));
    }

    [HttpPost("sales-orders/{id:long}/convert")]
    public async Task<ActionResult<ApiResponse<object>>> ConvertOrderToSale(long id, [FromQuery] string deviceId, CancellationToken ct)
    {
        var device = await ResolveDeviceAsync(deviceId, ct);
        var ord = await _db.SalesOrders.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new InvalidOperationException("Sales order not found.");
        var docTypeId = device.DefaultSalesDocTypeId ?? await _db.DocumentTypes.Where(d => d.TransactionKind == DocumentTransactionKind.Sales).Select(d => d.Id).FirstOrDefaultAsync(ct);
        if (docTypeId == 0) docTypeId = 1;
        var fyId = await CurrentFyIdAsync(ct);

        var inv = await _txService.CreateSalesAsync(new CreateSalesRequest(
            device.BranchId, docTypeId, fyId, ord.Id, false, DateOnly.FromDateTime(DateTime.Today), ord.CustomerId, device.GodownId, null, ord.PaymentMode, null, 0m, 0m, false,
            $"Converted from Mobile Order {ord.OrderNumber}",
            ord.Lines.Select(l => new SalesLineInput(l.ItemId, device.GodownId, null, l.Quantity, 0m, l.UnitPrice, l.DiscountPercent)).ToList()),
            _tenantContext.UserId ?? 0, ct);

        ord.Status = "Converted";
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<object>.Ok(inv, $"Order converted to Invoice {inv.InvoiceNumber}."));
    }

    [HttpPost("sales")]
    public async Task<ActionResult<ApiResponse<object>>> CreateSaleOrReturn([FromBody] MobileSalesRequest req, CancellationToken ct)
    {
        var kind = req.IsReturn ? "Return" : "Sale";
        if (!string.IsNullOrWhiteSpace(req.ClientOfflineId))
        {
            var dup = await _db.MobileIdempotencyRecords.AsNoTracking().FirstOrDefaultAsync(x => x.ClientOfflineId == req.ClientOfflineId && x.EntityKind == kind, ct);
            if (dup is not null) return Ok(ApiResponse<object>.Ok(new { id = dup.CreatedEntityId, invoiceNumber = dup.CreatedDocumentNumber, deduplicated = true }));
        }

        var device = await ResolveDeviceAsync(req.DeviceId, ct);
        var docTypeId = req.IsReturn
            ? (device.DefaultReturnDocTypeId ?? await _db.DocumentTypes.Where(d => d.TransactionKind == DocumentTransactionKind.SalesReturn).Select(d => d.Id).FirstOrDefaultAsync(ct))
            : (device.DefaultSalesDocTypeId ?? await _db.DocumentTypes.Where(d => d.TransactionKind == DocumentTransactionKind.Sales).Select(d => d.Id).FirstOrDefaultAsync(ct));
        if (docTypeId == 0) docTypeId = 1;
        var fyId = await CurrentFyIdAsync(ct);

        var inv = await _txService.CreateSalesAsync(new CreateSalesRequest(
            device.BranchId, docTypeId, fyId, null, req.IsReturn, req.InvoiceDate, req.CustomerId, device.GodownId, null, req.PaymentMode, null, 0m, 0m, false,
            req.Narration ?? $"Mobile {(req.IsReturn ? "Return" : "Sale")} ({device.DeviceNumber})",
            req.Lines.Select(l => new SalesLineInput(l.ItemId, device.GodownId, l.BatchNo, l.Quantity, l.FreeQuantity, l.UnitPrice, Math.Min(l.DiscountPercent, device.MaxDiscountPercent), 0m, 0m, 1m, 0m, l.SerialOrChassisNo, l.ExtraDetails)).ToList(),
            CashAmount: req.CashAmount, BankAmount: req.BankAmount, CreditAmount: req.CreditAmount, SalesmanId: _tenantContext.UserId),
            _tenantContext.UserId ?? 0, ct);

        await RecordIdempotencyAndGpsAsync(req.ClientOfflineId, kind, inv.Id, inv.InvoiceNumber, device.DeviceNumber, kind, req.CustomerId, req.Latitude, req.Longitude, $"{kind} {inv.InvoiceNumber}", ct);
        return Ok(ApiResponse<object>.Ok(inv, $"{kind} {inv.InvoiceNumber} saved."));
    }

    [HttpPost("receipts")]
    public async Task<ActionResult<ApiResponse<object>>> CreateReceipt([FromBody] MobileReceiptRequest req, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(req.ClientOfflineId))
        {
            var dup = await _db.MobileIdempotencyRecords.AsNoTracking().FirstOrDefaultAsync(x => x.ClientOfflineId == req.ClientOfflineId && x.EntityKind == "Receipt", ct);
            if (dup is not null) return Ok(ApiResponse<object>.Ok(new { id = dup.CreatedEntityId, voucherNumber = dup.CreatedDocumentNumber, deduplicated = true }));
        }

        var device = await ResolveDeviceAsync(req.DeviceId, ct);
        var cust = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == req.CustomerId, ct)
            ?? throw new InvalidOperationException("Customer not found.");
        var cashOrBankId = req.BankOrCashLedgerId ?? await _db.Ledgers.Where(l => l.Name.Contains("Cash") || l.Name.Contains("Bank")).Select(l => l.Id).FirstOrDefaultAsync(ct);
        if (cashOrBankId == 0) throw new InvalidOperationException("No Cash/Bank ledger configured.");

        var docTypeId = device.DefaultReceiptDocTypeId ?? await _db.DocumentTypes.Where(d => d.TransactionKind == DocumentTransactionKind.ReceiptVoucher).Select(d => d.Id).FirstOrDefaultAsync(ct);
        if (docTypeId == 0) docTypeId = 1;
        var fyId = await CurrentFyIdAsync(ct);

        var v = await _txService.CreateVoucherAsync(new CreateVoucherRequest(
            device.BranchId, docTypeId, fyId, VoucherType.Receipt, req.ReceiptDate, req.ReferenceNumber, null, null,
            req.Narration ?? $"Mobile Receipt ({req.PaymentMode}) · {device.DeviceNumber}",
            [
                new VoucherLineInput(cashOrBankId, null, req.Amount, 0m, req.PaymentMode),
                new VoucherLineInput(cust.LedgerId, null, 0m, req.Amount, $"Receipt from {cust.Name}")
            ], null), _tenantContext.UserId ?? 0, ct);

        await RecordIdempotencyAndGpsAsync(req.ClientOfflineId, "Receipt", v.Id, v.VoucherNumber, device.DeviceNumber, "Receipt", req.CustomerId, req.Latitude, req.Longitude, $"Receipt ₹{req.Amount}", ct);
        return Ok(ApiResponse<object>.Ok(v, $"Receipt {v.VoucherNumber} posted."));
    }

    [HttpPost("sync-offline-batch")]
    public async Task<ActionResult<ApiResponse<object>>> SyncOfflineBatch([FromBody] MobileOfflineBatchRequest req, CancellationToken ct)
    {
        var synced = new List<object>();
        var failed = new List<object>();

        foreach (var c in req.Customers ?? [])
        {
            try { var r = await CreateCustomer(c, ct); synced.Add(new { kind = "Customer", id = c.ClientOfflineId }); }
            catch (Exception ex) { failed.Add(new { kind = "Customer", id = c.ClientOfflineId, error = ex.Message }); }
        }
        foreach (var o in req.Orders ?? [])
        {
            try { var r = await CreateSalesOrder(o, ct); synced.Add(new { kind = "Order", id = o.ClientOfflineId }); }
            catch (Exception ex) { failed.Add(new { kind = "Order", id = o.ClientOfflineId, error = ex.Message }); }
        }
        foreach (var s in req.Sales ?? [])
        {
            try { var r = await CreateSaleOrReturn(s, ct); synced.Add(new { kind = "Sale", id = s.ClientOfflineId }); }
            catch (Exception ex) { failed.Add(new { kind = "Sale", id = s.ClientOfflineId, error = ex.Message }); }
        }
        foreach (var p in req.Receipts ?? [])
        {
            try { var r = await CreateReceipt(p, ct); synced.Add(new { kind = "Receipt", id = p.ClientOfflineId }); }
            catch (Exception ex) { failed.Add(new { kind = "Receipt", id = p.ClientOfflineId, error = ex.Message }); }
        }

        return Ok(ApiResponse<object>.Ok(new { syncedCount = synced.Count, failedCount = failed.Count, synced, failed }, "Offline batch processed."));
    }

    // ---------------- 4. MOBILE PRINT PAYLOAD (THERMAL + ZATCA QR) ----------------
    [HttpGet("print/{kind}/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> GetMobilePrintPayload(string kind, long id, CancellationToken ct)
    {
        var company = await _db.Companies.AsNoTracking().FirstOrDefaultAsync(ct);
        if (kind.Equals("sales", StringComparison.OrdinalIgnoreCase))
        {
            var inv = await _db.SalesInvoices.AsNoTracking().Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new InvalidOperationException("Invoice not found.");
            var cust = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == inv.CustomerId, ct);
            var vatTotal = inv.CgstTotal + inv.SgstTotal + inv.IgstTotal;
            var zatcaBase64 = BuildZatcaTlvBase64(company?.Name ?? "Company", company?.Gstin ?? "300000000000003", $"{inv.InvoiceDate:yyyy-MM-dd}T12:00:00Z", inv.GrandTotal, vatTotal);
            return Ok(ApiResponse<object>.Ok(new { companyName = company?.Name, companyGstin = company?.Gstin, customerName = cust?.Name ?? inv.BillingName, inv, zatcaQrBase64 = zatcaBase64 }));
        }
        var v = await _db.Vouchers.AsNoTracking().Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new InvalidOperationException("Voucher not found.");
        return Ok(ApiResponse<object>.Ok(new { companyName = company?.Name, voucher = v }));
    }

    // ---------------- 5. GPS TRAVEL ROUTE, VISITS & EOD SETTLEMENT ----------------
    [HttpPost("location-ping")]
    public async Task<ActionResult<ApiResponse<object>>> LogLocationPing([FromBody] MobileLocationPingRequest req, CancellationToken ct)
    {
        var log = new MobileLocationLog
        {
            DeviceNumber = req.DeviceId.Trim(),
            UserId = _tenantContext.UserId ?? 0,
            Latitude = req.Latitude,
            Longitude = req.Longitude,
            ActivityType = string.IsNullOrWhiteSpace(req.ActivityType) ? "Travel" : req.ActivityType,
            CustomerId = req.CustomerId,
            ReferenceNumber = req.ReferenceNumber,
            Notes = req.Notes,
            BatteryPercent = req.BatteryPercent,
            CapturedAtUtc = req.CapturedAtUtc ?? DateTime.UtcNow
        };
        _db.MobileLocationLogs.Add(log);
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<object>.Ok(log));
    }

    [HttpGet("location-history")]
    public async Task<ActionResult<ApiResponse<object>>> GetLocationHistory([FromQuery] long? userId, [FromQuery] DateOnly? date, CancellationToken ct)
    {
        var targetDate = date ?? DateOnly.FromDateTime(DateTime.Today);
        var fromUtc = targetDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var toUtc = targetDate.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);

        var q = _db.MobileLocationLogs.AsNoTracking().Where(l => l.CapturedAtUtc >= fromUtc && l.CapturedAtUtc <= toUtc);
        if (userId.HasValue && userId > 0) q = q.Where(l => l.UserId == userId.Value);

        var logs = await q.OrderBy(l => l.CapturedAtUtc).ToListAsync(ct);
        return Ok(ApiResponse<object>.Ok(logs));
    }

    [HttpGet("eod-summary")]
    public async Task<ActionResult<ApiResponse<object>>> GetEndOfDaySummary([FromQuery] string deviceId, [FromQuery] DateOnly? date, CancellationToken ct)
    {
        var device = await ResolveDeviceAsync(deviceId, ct);
        var d = date ?? DateOnly.FromDateTime(DateTime.Today);
        var sales = await _db.SalesInvoices.AsNoTracking()
            .Where(s => s.BranchId == device.BranchId && s.GodownId == device.GodownId && s.InvoiceDate == d)
            .ToListAsync(ct);

        return Ok(ApiResponse<object>.Ok(new
        {
            date = d,
            device = device.Name,
            billCount = sales.Count(s => !s.IsReturn),
            returnCount = sales.Count(s => s.IsReturn),
            totalSales = sales.Where(s => !s.IsReturn).Sum(s => s.GrandTotal),
            totalReturns = sales.Where(s => s.IsReturn).Sum(s => s.GrandTotal),
            cashCollected = sales.Where(s => !s.IsReturn).Sum(s => s.CashAmount),
            bankCollected = sales.Where(s => !s.IsReturn).Sum(s => s.BankAmount),
            creditTotal = sales.Where(s => !s.IsReturn).Sum(s => s.CreditAmount)
        }));
    }

    private async Task<PosTerminalDevice> ResolveDeviceAsync(string deviceId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) throw new InvalidOperationException("DeviceId is required.");
        var dev = await _db.PosTerminalDevices.FirstOrDefaultAsync(d => d.DeviceNumber == deviceId.Trim(), ct)
            ?? throw new InvalidOperationException($"Mobile device '{deviceId}' is not registered.");
        if (!dev.IsActive) throw new InvalidOperationException($"Mobile device '{deviceId}' is disabled by admin.");
        return dev;
    }

    private async Task<long> CurrentFyIdAsync(CancellationToken ct)
    {
        var fy = await _db.FinancialYears.Where(f => f.IsCurrent).Select(f => f.Id).FirstOrDefaultAsync(ct);
        return fy > 0 ? fy : 1;
    }

    private async Task RecordIdempotencyAndGpsAsync(string? offlineId, string kind, long entityId, string docNo, string deviceId, string activity, long? custId, double? lat, double? lng, string notes, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(offlineId))
        {
            _db.MobileIdempotencyRecords.Add(new MobileIdempotencyRecord
            {
                ClientOfflineId = offlineId.Trim(),
                EntityKind = kind,
                CreatedEntityId = entityId,
                CreatedDocumentNumber = docNo
            });
        }
        if (lat.HasValue && lng.HasValue)
        {
            _db.MobileLocationLogs.Add(new MobileLocationLog
            {
                DeviceNumber = deviceId,
                UserId = _tenantContext.UserId ?? 0,
                Latitude = lat.Value,
                Longitude = lng.Value,
                ActivityType = activity,
                CustomerId = custId,
                ReferenceNumber = docNo,
                Notes = notes,
                CapturedAtUtc = DateTime.UtcNow
            });
        }
        await _db.SaveChangesAsync(ct);
    }

    private static List<long> ParseIds(string? csv)
        => string.IsNullOrWhiteSpace(csv) ? [] : csv.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => long.TryParse(s.Trim(), out var id) ? id : 0).Where(id => id > 0).ToList();

    private static string BuildZatcaTlvBase64(string sellerName, string vatTrn, string isoTimestamp, decimal total, decimal vat)
    {
        var bytes = new List<byte>();
        void AddTag(byte tag, string val)
        {
            var b = Encoding.UTF8.GetBytes(val);
            bytes.Add(tag);
            bytes.Add((byte)b.Length);
            bytes.AddRange(b);
        }
        AddTag(1, sellerName);
        AddTag(2, vatTrn);
        AddTag(3, isoTimestamp);
        AddTag(4, total.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        AddTag(5, vat.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        return Convert.ToBase64String(bytes.ToArray());
    }
}
