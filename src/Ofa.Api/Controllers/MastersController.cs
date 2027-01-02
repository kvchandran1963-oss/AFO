using System.Text.RegularExpressions;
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

public sealed record UpsertItemRequest(
    long? Id,
    long BranchId,
    string Code,
    string Name,
    string? RegionalName,
    string? Barcode,
    bool IsAutoBarcode,
    string? PartNumber1,
    string? PartNumber2,
    string? MakeModel,
    long CategoryId,
    long? SubCategoryId,
    long? ItemTypeId,
    long? DiscountGroupId,
    long? MaterialTypeId,
    long? AnalyticsCentreId,
    long? BrandId,
    long? ColourId,
    long? SizeId,
    long? DesignId,
    long? RackId,
    int RackRowNumber,
    long? PreferredSupplierId,
    long BaseUnitId,
    long? SubUnit1Id,
    long? SubUnit2Id,
    decimal WeightInKg,
    string? HsnCode,
    long? TaxMasterId,
    long? CessMasterId,
    decimal CigaretteCessPerUnit,
    decimal CigaretteCessPercent,
    decimal PurchaseRate,
    decimal SalesRate,
    decimal WholesaleRate,
    decimal SpecialRate,
    decimal MinimumRate,
    decimal Mrp,
    decimal LandingCost,
    decimal OpeningStockQty,
    decimal OpeningStockRate,
    decimal CommissionPercent,
    bool TaxIncludedInSalesRate,
    bool TaxOnMrp,
    bool TrackBatch,
    bool TrackExpiry,
    bool IsBranchSyncEligible,
    decimal ReorderLevel,
    decimal MinStockLevel,
    decimal MaxStockLevel,
    string? WarrantyPeriod,
    string? Description,
    bool IsActive,
    bool TriggerBranchSync,
    string? ProfileAttributesJson = null);

public sealed record ItemGodownOpeningInput(long GodownId, decimal OpeningQuantity, decimal UnitCost, decimal Mrp, decimal SalesRate, string? BatchNo = null, DateOnly? ExpiryDate = null);
public sealed record ItemQtyPriceSlabInput(string SlabType, decimal MinQuantity, decimal MaxQuantity, decimal Rate, decimal DiscountPercent);
public sealed record ItemAlternateInput(long AlternateItemId, string MappingType, decimal Quantity, decimal Rate);
public sealed record ItemMediaInput(string MediaKind, string? Title, string UrlOrData);
public sealed record ItemFeatureInput(string FeatureName, string FeatureValue);

public sealed record SaveItemExtrasRequest(
    IReadOnlyList<ItemGodownOpeningInput> GodownStocks,
    IReadOnlyList<ItemQtyPriceSlabInput> QtyPriceSlabs,
    IReadOnlyList<ItemAlternateInput> Alternates,
    IReadOnlyList<ItemMediaInput> Medias,
    IReadOnlyList<ItemFeatureInput> Features);

public sealed record BulkRateUpdateRequest(
    long? CategoryId,
    long? BrandId,
    long? TaxMasterId,
    string TargetField,
    string Mode,
    decimal Percentage);

public sealed record UpsertPartyRequest(
    long? Id,
    long? BranchId,
    string Code,
    string Name,
    string? RegionalName,
    string? ContactPerson,
    string? ContactNumber,
    string? Phone,
    string? WhatsAppNumber,
    string? Email,
    string? Gstin,
    string? Pan,
    string? Aadhaar,
    string StateCode,
    long? StateId,
    long? DistrictId,
    long? AreaId,
    long? RouteId,
    long? CustomerTypeId,
    long? AgentId,
    long? SalesmanId,
    long? PriceListId,
    long? CurrencyId,
    string? AddressLine1,
    string? AddressLine2,
    string? City,
    string? PinCode,
    string? BankName,
    string? BankAccountNo,
    string? IfscCode,
    decimal OpeningBalance,
    string? OpeningBalanceType,
    int CreditDays,
    decimal CreditLimit,
    string? CreditDaysExceedAction,
    string? CreditAmountExceedAction,
    int InvoiceCreditDays,
    decimal SingleInvoiceCreditLimit,
    int MaxOpenCreditBills,
    string? PriceTier,
    bool ListedInSupplier,
    string? Remarks,
    bool IsActive = true);

public sealed record UpsertLedgerRequest(
    long? Id,
    long LedgerGroupId,
    long? BranchId,
    string Code,
    string Name,
    decimal OpeningBalance,
    string OpeningBalanceType,
    bool EnableBillByBillAgeing,
    int CreditDays,
    decimal CreditLimit,
    string? Gstin,
    string StateCode);

[ApiController]
[Route("api/masters")]
[Authorize]
public sealed partial class MastersController : ControllerBase
{
    private readonly TenantDbContext _db;
    private readonly IMasterSyncService _syncService;
    private readonly IBarcodeService _barcodeService;
    private readonly IBranchSyncEngine _branchSync;

    [GeneratedRegex(@"^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z]{1}[1-9A-Z]{1}Z[0-9A-Z]{1}$", RegexOptions.IgnoreCase)]
    private static partial Regex GstinRegex();

    [GeneratedRegex(@"^[A-Z]{4}0[A-Z0-9]{6}$", RegexOptions.IgnoreCase)]
    private static partial Regex IfscRegex();

    public MastersController(
        TenantDbContext db,
        IMasterSyncService syncService,
        IBarcodeService barcodeService,
        IBranchSyncEngine branchSync)
    {
        _db = db;
        _syncService = syncService;
        _barcodeService = barcodeService;
        _branchSync = branchSync;
    }

    // --- Items (Server-side paged + multi-filter PHP register) ---
    [HttpGet("items")]
    public async Task<ActionResult<ApiResponse<PagedResult<Item>>>> GetItems(
        [FromQuery] PagedRequest req,
        [FromQuery] long? categoryId,
        [FromQuery] long? brandId,
        [FromQuery] long? taxMasterId,
        [FromQuery] long? materialTypeId,
        [FromQuery] bool? isActive,
        CancellationToken ct)
    {
        var query = _db.Items.AsNoTracking().AsQueryable();
        if (categoryId.HasValue) query = query.Where(i => i.CategoryId == categoryId.Value);
        if (brandId.HasValue) query = query.Where(i => i.BrandId == brandId.Value);
        if (taxMasterId.HasValue) query = query.Where(i => i.TaxMasterId == taxMasterId.Value);
        if (materialTypeId.HasValue) query = query.Where(i => i.MaterialTypeId == materialTypeId.Value);
        if (isActive.HasValue) query = query.Where(i => i.IsActive == isActive.Value);
        if (!string.IsNullOrWhiteSpace(req.Search))
        {
            var q = req.Search.Trim();
            query = query.Where(i => i.Name.Contains(q) || i.Code.Contains(q)
                || (i.Barcode != null && i.Barcode.Contains(q))
                || (i.PartNumber1 != null && i.PartNumber1.Contains(q))
                || (i.HsnCode != null && i.HsnCode.Contains(q)));
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(i => i.Id)
            .Skip((req.ClampedPage - 1) * req.ClampedPageSize)
            .Take(req.ClampedPageSize)
            .ToListAsync(ct);

        return Ok(ApiResponse<PagedResult<Item>>.Ok(new PagedResult<Item>
        {
            Items = items,
            Page = req.ClampedPage,
            PageSize = req.ClampedPageSize,
            TotalCount = total
        }));
    }

    [HttpPost("items")]
    public async Task<ActionResult<ApiResponse<Item>>> UpsertItem([FromBody] UpsertItemRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Code))
            throw new InvalidOperationException("Item Code and Item Name are required.");

        var normalizedCode = request.Code.Trim().ToUpperInvariant();
        var duplicate = await _db.Items.AnyAsync(i => i.Code == normalizedCode && i.Id != (request.Id ?? 0), ct);
        if (duplicate) throw new InvalidOperationException($"Item code '{normalizedCode}' already exists.");

        Item item;
        if (request.Id.HasValue && request.Id.Value > 0)
        {
            item = await _db.Items.FirstOrDefaultAsync(i => i.Id == request.Id.Value, ct)
                ?? throw new InvalidOperationException("Item not found.");
        }
        else
        {
            item = new Item { BranchId = request.BranchId > 0 ? request.BranchId : 1 };
            _db.Items.Add(item);
        }

        item.Code = normalizedCode;
        item.Name = request.Name.Trim();
        item.RegionalName = request.RegionalName?.Trim();
        if (request.PurchaseRate < 0m || request.SalesRate < 0m || request.Mrp < 0m)
            throw new InvalidOperationException("Item rates (Purchase, Sales, MRP) cannot be negative.");

        item.IsAutoBarcode = request.IsAutoBarcode;
        if (request.IsAutoBarcode)
        {
            // Lock auto-generated barcode: never accept manual edits when IsAutoBarcode is ON
            if (item.Id == 0 || string.IsNullOrWhiteSpace(item.Barcode))
                item.Barcode = await _barcodeService.GenerateNextBarcodeAsync(item.BranchId, request.CategoryId, ct);
        }
        else
        {
            if (string.IsNullOrWhiteSpace(request.Barcode))
                throw new InvalidOperationException("Enter a manual Barcode or turn ON Auto Barcode.");
            item.Barcode = request.Barcode.Trim();
        }
        item.PartNumber1 = request.PartNumber1?.Trim();
        item.PartNumber2 = request.PartNumber2?.Trim();
        item.MakeModel = request.MakeModel?.Trim();
        item.CategoryId = request.CategoryId > 0 ? request.CategoryId : await _db.ItemCategories.Select(c => c.Id).FirstOrDefaultAsync(ct);
        item.SubCategoryId = request.SubCategoryId;
        item.ItemTypeId = request.ItemTypeId;
        item.DiscountGroupId = request.DiscountGroupId;
        item.MaterialTypeId = request.MaterialTypeId;
        item.AnalyticsCentreId = request.AnalyticsCentreId;
        item.BrandId = request.BrandId;
        item.ColourId = request.ColourId;
        item.SizeId = request.SizeId;
        item.DesignId = request.DesignId;
        item.RackId = request.RackId;
        item.RackRowNumber = request.RackRowNumber > 0 ? request.RackRowNumber : 1;
        item.PreferredSupplierId = request.PreferredSupplierId;
        item.BaseUnitId = request.BaseUnitId > 0 ? request.BaseUnitId : await _db.UnitsOfMeasure.Select(u => u.Id).FirstOrDefaultAsync(ct);
        item.SubUnit1Id = request.SubUnit1Id;
        item.SubUnit2Id = request.SubUnit2Id;
        item.WeightInKg = request.WeightInKg;
        item.HsnCode = request.HsnCode?.Trim();
        item.TaxMasterId = request.TaxMasterId;
        item.CessMasterId = request.CessMasterId;
        item.CigaretteCessPerUnit = request.CigaretteCessPerUnit;
        item.CigaretteCessPercent = request.CigaretteCessPercent;
        item.PurchaseRate = request.PurchaseRate;
        item.SalesRate = request.SalesRate;
        item.WholesaleRate = request.WholesaleRate;
        item.SpecialRate = request.SpecialRate;
        item.MinimumRate = request.MinimumRate;
        item.Mrp = request.Mrp;
        item.LandingCost = request.LandingCost > 0 ? request.LandingCost : request.PurchaseRate;
        item.OpeningStockQty = request.OpeningStockQty;
        item.OpeningStockRate = request.OpeningStockRate;
        item.CommissionPercent = request.CommissionPercent;
        item.TaxIncludedInSalesRate = request.TaxIncludedInSalesRate;
        item.TaxOnMrp = request.TaxOnMrp;
        item.TrackBatch = request.TrackBatch;
        item.TrackExpiry = request.TrackExpiry;
        item.IsBranchSyncEligible = request.IsBranchSyncEligible;
        item.ReorderLevel = request.ReorderLevel;
        item.MinStockLevel = request.MinStockLevel;
        item.MaxStockLevel = request.MaxStockLevel;
        item.WarrantyPeriod = request.WarrantyPeriod?.Trim();
        item.Description = request.Description?.Trim();
        item.ProfileAttributesJson = request.ProfileAttributesJson;
        item.IsActive = request.IsActive;

        await _db.SaveChangesAsync(ct);
        item.SyncVersion = await _syncService.BumpEntityVersionAsync("items", ct);
        await _db.SaveChangesAsync(ct);

        if (request.TriggerBranchSync && item.IsBranchSyncEligible)
        {
            await _branchSync.EvaluateAndDispatchAsync(new BranchSyncInput(
                item.BranchId, item.Id, item.OriginRecordId, BranchSyncEntityType.ItemMaster,
                item.Id, item.CategoryId, item.ItemTypeId, item.BrandId,
                item.PurchaseRate, item.SalesRate, item.LandingCost, item.Mrp), ct);
        }

        return Ok(ApiResponse<Item>.Ok(item, "Item saved."));
    }

    [HttpGet("items/{id:long}/extras")]
    public async Task<ActionResult<ApiResponse<object>>> GetItemExtras(long id, CancellationToken ct)
    {
        var godowns = await _db.Godowns.AsNoTracking().OrderBy(g => g.Name).ToListAsync(ct);
        var balances = await _db.ItemStockBalances.AsNoTracking().Where(b => b.ItemId == id).ToListAsync(ct);
        var slabs = await _db.ItemQuantityPriceSlabs.AsNoTracking().Where(s => s.ItemId == id).OrderBy(s => s.MinQuantity).ToListAsync(ct);
        var alternates = await _db.ItemAlternateMappings.AsNoTracking().Where(a => a.ItemId == id).ToListAsync(ct);
        var medias = await _db.ItemMedias.AsNoTracking().Where(m => m.ItemId == id).ToListAsync(ct);
        var features = await _db.ItemFeatureValues.AsNoTracking().Where(f => f.ItemId == id).ToListAsync(ct);
        return Ok(ApiResponse<object>.Ok(new { godowns, balances, slabs, alternates, medias, features }));
    }

    [HttpPut("items/{id:long}/extras")]
    public async Task<ActionResult<ApiResponse<object>>> SaveItemExtras(long id, [FromBody] SaveItemExtrasRequest req, CancellationToken ct)
    {
        var item = await _db.Items.FirstOrDefaultAsync(i => i.Id == id, ct) ?? throw new InvalidOperationException("Item not found.");

        foreach (var g in req.GodownStocks)
        {
            if (g.GodownId <= 0) continue;
            var batchNo = string.IsNullOrWhiteSpace(g.BatchNo) ? "OPENING" : g.BatchNo.Trim();
            var bal = await _db.ItemStockBalances.FirstOrDefaultAsync(b => b.BranchId == item.BranchId && b.GodownId == g.GodownId && b.ItemId == id && b.BatchNo == batchNo, ct);
            if (bal is null)
            {
                if (g.OpeningQuantity <= 0) continue;
                _db.ItemStockBalances.Add(new ItemStockBalance
                {
                    BranchId = item.BranchId,
                    GodownId = g.GodownId,
                    ItemId = id,
                    BatchNo = batchNo,
                    ExpiryDate = g.ExpiryDate,
                    AvailableQuantity = g.OpeningQuantity,
                    AverageCost = g.UnitCost,
                    BatchMrp = g.Mrp,
                    BatchSalesRate = g.SalesRate
                });
            }
            else
            {
                bal.ExpiryDate = g.ExpiryDate;
                bal.AvailableQuantity = g.OpeningQuantity;
                bal.AverageCost = g.UnitCost;
                bal.BatchMrp = g.Mrp;
                bal.BatchSalesRate = g.SalesRate;
            }
        }

        var oldSlabs = await _db.ItemQuantityPriceSlabs.Where(s => s.ItemId == id).ToListAsync(ct);
        _db.ItemQuantityPriceSlabs.RemoveRange(oldSlabs);
        foreach (var s in req.QtyPriceSlabs)
            _db.ItemQuantityPriceSlabs.Add(new ItemQuantityPriceSlab { ItemId = id, SlabType = s.SlabType, MinQuantity = s.MinQuantity, MaxQuantity = s.MaxQuantity, Rate = s.Rate, DiscountPercent = s.DiscountPercent });

        var oldAlts = await _db.ItemAlternateMappings.Where(a => a.ItemId == id).ToListAsync(ct);
        _db.ItemAlternateMappings.RemoveRange(oldAlts);
        foreach (var a in req.Alternates.Where(x => x.AlternateItemId > 0))
            _db.ItemAlternateMappings.Add(new ItemAlternateMapping { ItemId = id, AlternateItemId = a.AlternateItemId, MappingType = a.MappingType, Quantity = a.Quantity, Rate = a.Rate });

        var oldMedias = await _db.ItemMedias.Where(m => m.ItemId == id).ToListAsync(ct);
        _db.ItemMedias.RemoveRange(oldMedias);
        foreach (var m in req.Medias.Where(x => !string.IsNullOrWhiteSpace(x.UrlOrData)))
            _db.ItemMedias.Add(new ItemMedia { ItemId = id, MediaKind = m.MediaKind, Title = m.Title, UrlOrData = m.UrlOrData });

        var oldFeatures = await _db.ItemFeatureValues.Where(f => f.ItemId == id).ToListAsync(ct);
        _db.ItemFeatureValues.RemoveRange(oldFeatures);
        foreach (var f in req.Features.Where(x => !string.IsNullOrWhiteSpace(x.FeatureName)))
            _db.ItemFeatureValues.Add(new ItemFeatureValue { ItemId = id, FeatureName = f.FeatureName, FeatureValue = f.FeatureValue });

        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Item extended configuration saved."));
    }

    [HttpPost("items/bulk-rate-update")]
    public async Task<ActionResult<ApiResponse<object>>> BulkUpdateItemRates([FromBody] BulkRateUpdateRequest req, CancellationToken ct)
    {
        if (req.Percentage <= 0) throw new InvalidOperationException("Percentage must be greater than 0.");
        var q = _db.Items.AsQueryable();
        if (req.CategoryId.HasValue) q = q.Where(i => i.CategoryId == req.CategoryId.Value);
        if (req.BrandId.HasValue) q = q.Where(i => i.BrandId == req.BrandId.Value);
        if (req.TaxMasterId.HasValue) q = q.Where(i => i.TaxMasterId == req.TaxMasterId.Value);

        var items = await q.ToListAsync(ct);
        var mult = req.Mode == "Decrease" ? 1m - (req.Percentage / 100m) : 1m + (req.Percentage / 100m);
        foreach (var i in items)
        {
            switch (req.TargetField)
            {
                case "SalesRate": i.SalesRate = Math.Round(i.SalesRate * mult, 2); break;
                case "WholesaleRate": i.WholesaleRate = Math.Round(i.WholesaleRate * mult, 2); break;
                case "Mrp": i.Mrp = Math.Round(i.Mrp * mult, 2); break;
                case "SpecialRate": i.SpecialRate = Math.Round(i.SpecialRate * mult, 2); break;
                default: throw new InvalidOperationException("Unsupported target rate field.");
            }
        }
        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("items", ct);
        return Ok(ApiResponse<object>.Ok(new { updatedCount = items.Count }, $"Updated rates for {items.Count} items."));
    }

    [HttpDelete("items/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteItem(long id, CancellationToken ct)
    {
        var item = await _db.Items.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (item is null) return NotFound(ApiResponse<object>.Fail("Item not found.", ErrorCodes.NotFound));
        item.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("items", ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Item deleted."));
    }

    // --- Customers (Full PHP 27+ Fields + GSTIN/IFSC Regex + Ledger Opening Sync + Snapshot) ---
    [HttpGet("customers")]
    public async Task<ActionResult<ApiResponse<PagedResult<Customer>>>> GetCustomers([FromQuery] PagedRequest req, [FromQuery] long? areaId, [FromQuery] long? customerTypeId, CancellationToken ct)
    {
        var query = _db.Customers.AsNoTracking().AsQueryable();
        if (areaId.HasValue) query = query.Where(c => c.AreaId == areaId.Value);
        if (customerTypeId.HasValue) query = query.Where(c => c.CustomerTypeId == customerTypeId.Value);
        if (!string.IsNullOrWhiteSpace(req.Search))
        {
            var q = req.Search.Trim();
            query = query.Where(c => c.Name.Contains(q) || c.Code.Contains(q)
                || (c.Phone != null && c.Phone.Contains(q))
                || (c.Gstin != null && c.Gstin.Contains(q)));
        }
        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(c => c.Name).Skip((req.ClampedPage - 1) * req.ClampedPageSize).Take(req.ClampedPageSize).ToListAsync(ct);
        return Ok(ApiResponse<PagedResult<Customer>>.Ok(new PagedResult<Customer> { Items = items, Page = req.ClampedPage, PageSize = req.ClampedPageSize, TotalCount = total }));
    }

    [HttpGet("customers/{id:long}/snapshot")]
    public async Task<ActionResult<ApiResponse<object>>> GetCustomerSnapshot(long id, CancellationToken ct)
    {
        var c = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new InvalidOperationException("Customer not found.");
        var openBills = await _db.BillAgeings.AsNoTracking()
            .Where(b => b.PartyLedgerId == c.LedgerId && !b.IsFullySettled)
            .ToListAsync(ct);
        var outstanding = openBills.Sum(b => b.BillAmount - b.SettledAmount);
        return Ok(ApiResponse<object>.Ok(new
        {
            customerId = c.Id,
            c.Code,
            outstanding,
            openBillCount = openBills.Count,
            redeemablePoints = c.TotalLoyaltyPoints - c.RedeemedLoyaltyPoints
        }));
    }

    [HttpPost("customers")]
    public async Task<ActionResult<ApiResponse<Customer>>> UpsertCustomer([FromBody] UpsertPartyRequest request, CancellationToken ct)
    {
        ValidatePartyRequest(request);
        var code = string.IsNullOrWhiteSpace(request.Code) ? $"CUST-{DateTime.UtcNow:HHmmssfff}" : request.Code.Trim().ToUpperInvariant();
        var name = request.Name.Trim();

        Customer entity;
        Ledger? ledger;
        if (request.Id.HasValue && request.Id.Value > 0)
        {
            entity = await _db.Customers.FirstOrDefaultAsync(c => c.Id == request.Id.Value, ct)
                ?? throw new InvalidOperationException("Customer not found.");
            ledger = await _db.Ledgers.FirstOrDefaultAsync(l => l.Id == entity.LedgerId, ct);
        }
        else
        {
            var dup = await _db.Customers.AnyAsync(c => c.Code == code || (c.Name == name && c.Phone == request.Phone && !string.IsNullOrEmpty(request.Phone)), ct);
            if (dup) throw new InvalidOperationException($"Customer '{name}' ({code}) already exists.");

            var debtorsGroupId = await _db.LedgerGroups.Where(g => g.Code == "DEBTORS").Select(g => g.Id).FirstOrDefaultAsync(ct);
            ledger = new Ledger
            {
                LedgerGroupId = debtorsGroupId,
                BranchId = request.BranchId,
                Code = $"CUS-{code}",
                Name = name,
                EnableBillByBillAgeing = true
            };
            _db.Ledgers.Add(ledger);
            await _db.SaveChangesAsync(ct);

            entity = new Customer { LedgerId = ledger.Id };
            _db.Customers.Add(entity);
        }

        if (ledger is not null)
        {
            ledger.Name = name;
            ledger.OpeningBalance = request.OpeningBalance;
            ledger.OpeningBalanceType = string.IsNullOrWhiteSpace(request.OpeningBalanceType) ? "Dr" : request.OpeningBalanceType;
            ledger.CreditDays = request.CreditDays;
            ledger.CreditLimit = request.CreditLimit;
            ledger.Gstin = request.Gstin?.Trim().ToUpperInvariant();
            ledger.StateCode = string.IsNullOrWhiteSpace(request.StateCode) ? "32" : request.StateCode.Trim().PadLeft(2, '0');
            ledger.Phone = request.Phone?.Trim();
            ledger.Email = request.Email?.Trim();
        }

        ApplyCommonPartyFields(entity, code, name, request);
        entity.WhatsAppNumber = string.IsNullOrWhiteSpace(request.WhatsAppNumber) ? request.Phone?.Trim() : request.WhatsAppNumber.Trim();
        entity.Aadhaar = request.Aadhaar?.Trim();
        entity.CustomerTypeId = request.CustomerTypeId;
        entity.SalesmanId = request.SalesmanId;
        entity.CreditLimit = request.CreditLimit;
        entity.InvoiceCreditDays = request.InvoiceCreditDays;
        entity.SingleInvoiceCreditLimit = request.SingleInvoiceCreditLimit;
        entity.MaxOpenCreditBills = request.MaxOpenCreditBills;
        entity.PriceTier = request.PriceTier;
        entity.ListedInSupplier = request.ListedInSupplier;

        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("customers", ct);
        await _syncService.BumpEntityVersionAsync("ledgers", ct);
        return Ok(ApiResponse<Customer>.Ok(entity, "Customer saved."));
    }

    [HttpDelete("customers/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteCustomer(long id, CancellationToken ct)
    {
        var c = await _db.Customers.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return NotFound(ApiResponse<object>.Fail("Customer not found.", ErrorCodes.NotFound));
        c.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("customers", ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Customer deleted."));
    }

    // --- Suppliers ---
    [HttpGet("suppliers")]
    public async Task<ActionResult<ApiResponse<PagedResult<Supplier>>>> GetSuppliers([FromQuery] PagedRequest req, [FromQuery] long? areaId, CancellationToken ct)
    {
        var query = _db.Suppliers.AsNoTracking().AsQueryable();
        if (areaId.HasValue) query = query.Where(s => s.AreaId == areaId.Value);
        if (!string.IsNullOrWhiteSpace(req.Search))
        {
            var q = req.Search.Trim();
            query = query.Where(s => s.Name.Contains(q) || s.Code.Contains(q)
                || (s.Phone != null && s.Phone.Contains(q))
                || (s.Gstin != null && s.Gstin.Contains(q)));
        }
        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(s => s.Name).Skip((req.ClampedPage - 1) * req.ClampedPageSize).Take(req.ClampedPageSize).ToListAsync(ct);
        return Ok(ApiResponse<PagedResult<Supplier>>.Ok(new PagedResult<Supplier> { Items = items, Page = req.ClampedPage, PageSize = req.ClampedPageSize, TotalCount = total }));
    }

    [HttpPost("suppliers")]
    public async Task<ActionResult<ApiResponse<Supplier>>> UpsertSupplier([FromBody] UpsertPartyRequest request, CancellationToken ct)
    {
        ValidatePartyRequest(request);
        var code = string.IsNullOrWhiteSpace(request.Code) ? $"SUP-{DateTime.UtcNow:HHmmssfff}" : request.Code.Trim().ToUpperInvariant();
        var name = request.Name.Trim();

        Supplier entity;
        Ledger? ledger;
        if (request.Id.HasValue && request.Id.Value > 0)
        {
            entity = await _db.Suppliers.FirstOrDefaultAsync(s => s.Id == request.Id.Value, ct)
                ?? throw new InvalidOperationException("Supplier not found.");
            ledger = await _db.Ledgers.FirstOrDefaultAsync(l => l.Id == entity.LedgerId, ct);
        }
        else
        {
            var dup = await _db.Suppliers.AnyAsync(s => s.Code == code || s.Name == name, ct);
            if (dup) throw new InvalidOperationException($"Supplier '{name}' ({code}) already exists.");

            var creditorsGroupId = await _db.LedgerGroups.Where(g => g.Code == "CREDITORS").Select(g => g.Id).FirstOrDefaultAsync(ct);
            ledger = new Ledger
            {
                LedgerGroupId = creditorsGroupId,
                BranchId = request.BranchId,
                Code = $"SUP-{code}",
                Name = name,
                EnableBillByBillAgeing = true
            };
            _db.Ledgers.Add(ledger);
            await _db.SaveChangesAsync(ct);

            entity = new Supplier { LedgerId = ledger.Id };
            _db.Suppliers.Add(entity);
        }

        if (ledger is not null)
        {
            ledger.Name = name;
            ledger.OpeningBalance = request.OpeningBalance;
            ledger.OpeningBalanceType = string.IsNullOrWhiteSpace(request.OpeningBalanceType) ? "Cr" : request.OpeningBalanceType;
            ledger.CreditDays = request.CreditDays;
            ledger.CreditLimit = request.CreditLimit;
            ledger.Gstin = request.Gstin?.Trim().ToUpperInvariant();
            ledger.StateCode = string.IsNullOrWhiteSpace(request.StateCode) ? "32" : request.StateCode.Trim().PadLeft(2, '0');
            ledger.Phone = request.Phone?.Trim();
            ledger.Email = request.Email?.Trim();
        }

        entity.BranchId = request.BranchId;
        entity.Code = code;
        entity.Name = name;
        entity.RegionalName = request.RegionalName?.Trim();
        entity.ContactPerson = request.ContactPerson?.Trim();
        entity.ContactNumber = request.ContactNumber?.Trim();
        entity.Phone = request.Phone?.Trim();
        entity.Email = request.Email?.Trim();
        entity.Gstin = request.Gstin?.Trim().ToUpperInvariant();
        entity.Pan = request.Pan?.Trim().ToUpperInvariant();
        entity.StateCode = string.IsNullOrWhiteSpace(request.StateCode) ? "32" : request.StateCode.Trim().PadLeft(2, '0');
        entity.StateId = request.StateId;
        entity.DistrictId = request.DistrictId;
        entity.AreaId = request.AreaId;
        entity.RouteId = request.RouteId;
        entity.AgentId = request.AgentId;
        entity.PriceListId = request.PriceListId;
        entity.CurrencyId = request.CurrencyId;
        entity.AddressLine1 = request.AddressLine1?.Trim();
        entity.AddressLine2 = request.AddressLine2?.Trim();
        entity.City = request.City?.Trim();
        entity.PinCode = request.PinCode?.Trim();
        entity.BankName = request.BankName?.Trim();
        entity.BankAccountNo = request.BankAccountNo?.Trim();
        entity.IfscCode = request.IfscCode?.Trim().ToUpperInvariant();
        entity.OpeningBalance = request.OpeningBalance;
        entity.OpeningBalanceType = string.IsNullOrWhiteSpace(request.OpeningBalanceType) ? "Cr" : request.OpeningBalanceType;
        entity.CreditDays = request.CreditDays;
        entity.CreditLimit = request.CreditLimit;
        entity.CreditDaysExceedAction = string.IsNullOrWhiteSpace(request.CreditDaysExceedAction) ? "Warning" : request.CreditDaysExceedAction;
        entity.CreditAmountExceedAction = string.IsNullOrWhiteSpace(request.CreditAmountExceedAction) ? "Warning" : request.CreditAmountExceedAction;
        entity.Remarks = request.Remarks?.Trim();
        entity.IsActive = request.IsActive;

        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("suppliers", ct);
        await _syncService.BumpEntityVersionAsync("ledgers", ct);
        return Ok(ApiResponse<Supplier>.Ok(entity, "Supplier saved."));
    }

    [HttpDelete("suppliers/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteSupplier(long id, CancellationToken ct)
    {
        var s = await _db.Suppliers.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s is null) return NotFound(ApiResponse<object>.Fail("Supplier not found.", ErrorCodes.NotFound));
        s.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("suppliers", ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Supplier deleted."));
    }

    private static void ValidatePartyRequest(UpsertPartyRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Name))
            throw new InvalidOperationException("Party Name is required.");
        if (!string.IsNullOrWhiteSpace(r.Gstin) && !GstinRegex().IsMatch(r.Gstin.Replace(" ", "")))
            throw new InvalidOperationException("Invalid 15-character GSTIN format (e.g. 32AABCU9603R1ZM).");
        if (!string.IsNullOrWhiteSpace(r.IfscCode) && !IfscRegex().IsMatch(r.IfscCode.Trim()))
            throw new InvalidOperationException("Invalid 11-character IFSC format (e.g. SBIN0001234).");
    }

    private static void ApplyCommonPartyFields(Customer entity, string code, string name, UpsertPartyRequest request)
    {
        entity.BranchId = request.BranchId;
        entity.Code = code;
        entity.Name = name;
        entity.RegionalName = request.RegionalName?.Trim();
        entity.ContactPerson = request.ContactPerson?.Trim();
        entity.ContactNumber = request.ContactNumber?.Trim();
        entity.Phone = request.Phone?.Trim();
        entity.Email = request.Email?.Trim();
        entity.Gstin = request.Gstin?.Trim().ToUpperInvariant();
        entity.Pan = request.Pan?.Trim().ToUpperInvariant();
        entity.StateCode = string.IsNullOrWhiteSpace(request.StateCode) ? "32" : request.StateCode.Trim().PadLeft(2, '0');
        entity.StateId = request.StateId;
        entity.DistrictId = request.DistrictId;
        entity.AreaId = request.AreaId;
        entity.RouteId = request.RouteId;
        entity.AgentId = request.AgentId;
        entity.PriceListId = request.PriceListId;
        entity.CurrencyId = request.CurrencyId;
        entity.AddressLine1 = request.AddressLine1?.Trim();
        entity.AddressLine2 = request.AddressLine2?.Trim();
        entity.City = request.City?.Trim();
        entity.PinCode = request.PinCode?.Trim();
        entity.BankName = request.BankName?.Trim();
        entity.BankAccountNo = request.BankAccountNo?.Trim();
        entity.IfscCode = request.IfscCode?.Trim().ToUpperInvariant();
        entity.OpeningBalance = request.OpeningBalance;
        entity.OpeningBalanceType = string.IsNullOrWhiteSpace(request.OpeningBalanceType) ? "Dr" : request.OpeningBalanceType;
        entity.CreditDays = request.CreditDays;
        entity.CreditDaysExceedAction = string.IsNullOrWhiteSpace(request.CreditDaysExceedAction) ? "Warning" : request.CreditDaysExceedAction;
        entity.CreditAmountExceedAction = string.IsNullOrWhiteSpace(request.CreditAmountExceedAction) ? "Warning" : request.CreditAmountExceedAction;
        entity.Remarks = request.Remarks?.Trim();
        entity.IsActive = request.IsActive;
    }

    // --- Accounting Ledgers & Groups ---
    [HttpGet("ledger-groups")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<LedgerGroup>>>> GetLedgerGroups(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<LedgerGroup>>.Ok(
            await _db.LedgerGroups.AsNoTracking().OrderBy(g => g.HierarchyPath).ThenBy(g => g.SortOrder).ToListAsync(ct)));

    [HttpPost("ledger-groups")]
    public async Task<ActionResult<ApiResponse<LedgerGroup>>> CreateLedgerGroup([FromBody] LedgerGroup group, CancellationToken ct)
    {
        group.Code = group.Code.Trim().ToUpperInvariant();
        group.Name = group.Name.Trim();

        if (group.ParentGroupId.HasValue)
        {
            var parent = await _db.LedgerGroups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == group.ParentGroupId.Value, ct)
                ?? throw new InvalidOperationException("Parent ledger group not found.");

            // Sub-groups automatically inherit accounting behavior from their parent group
            group.Nature = parent.Nature;
            group.AffectsGrossProfit = parent.AffectsGrossProfit;
            group.CashFlowCategory = parent.CashFlowCategory;
            group.Depth = parent.Depth + 1;
        }
        else
        {
            group.Depth = 0;
        }

        _db.LedgerGroups.Add(group);
        await _db.SaveChangesAsync(ct);

        if (group.ParentGroupId.HasValue)
        {
            var parentPath = await _db.LedgerGroups.AsNoTracking()
                .Where(g => g.Id == group.ParentGroupId.Value)
                .Select(g => g.HierarchyPath)
                .FirstOrDefaultAsync(ct) ?? "/";
            group.HierarchyPath = $"{parentPath}{group.Id}/";
        }
        else
        {
            group.HierarchyPath = $"/{group.Id}/";
        }

        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<LedgerGroup>.Ok(group, "Ledger group saved."));
    }

    [HttpGet("ledgers")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<Ledger>>>> GetLedgers(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<Ledger>>.Ok(await _db.Ledgers.AsNoTracking().OrderBy(l => l.Name).ToListAsync(ct)));

    [HttpPost("ledgers")]
    public async Task<ActionResult<ApiResponse<Ledger>>> UpsertLedger([FromBody] UpsertLedgerRequest request, CancellationToken ct)
    {
        Ledger entity;
        if (request.Id.HasValue && request.Id.Value > 0)
        {
            entity = await _db.Ledgers.FirstOrDefaultAsync(l => l.Id == request.Id.Value, ct)
                ?? throw new InvalidOperationException("Ledger not found.");
        }
        else
        {
            entity = new Ledger();
            _db.Ledgers.Add(entity);
        }

        entity.LedgerGroupId = request.LedgerGroupId;
        entity.BranchId = request.BranchId;
        entity.Code = request.Code.Trim().ToUpperInvariant();
        entity.Name = request.Name.Trim();
        entity.OpeningBalance = request.OpeningBalance;
        entity.OpeningBalanceType = request.OpeningBalanceType;
        entity.EnableBillByBillAgeing = request.EnableBillByBillAgeing;
        entity.CreditDays = request.CreditDays;
        entity.CreditLimit = request.CreditLimit;
        entity.Gstin = request.Gstin;
        entity.StateCode = request.StateCode;

        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("ledgers", ct);
        return Ok(ApiResponse<Ledger>.Ok(entity, "Ledger saved."));
    }

    [HttpGet("categories")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ItemCategory>>>> GetCategories(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ItemCategory>>.Ok(await _db.ItemCategories.AsNoTracking().OrderBy(c => c.Name).ToListAsync(ct)));

    [HttpPost("categories")]
    public async Task<ActionResult<ApiResponse<ItemCategory>>> UpsertCategory([FromBody] ItemCategory category, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(category.Code) || string.IsNullOrWhiteSpace(category.Name))
            throw new InvalidOperationException("Category Code and Name are required.");
        var code = category.Code.Trim().ToUpperInvariant();
        if (await _db.ItemCategories.AnyAsync(c => c.Code == code && c.Id != category.Id, ct))
            throw new InvalidOperationException($"Category code '{code}' already exists.");

        ItemCategory entity = category.Id > 0
            ? await _db.ItemCategories.FirstOrDefaultAsync(c => c.Id == category.Id, ct) ?? throw new InvalidOperationException("Category not found.")
            : new ItemCategory();
        if (category.Id == 0) _db.ItemCategories.Add(entity);

        entity.Code = code;
        entity.Name = category.Name.Trim();
        entity.RegionalName = category.RegionalName?.Trim();
        entity.ParentCategoryId = category.ParentCategoryId;
        entity.ItemTypeId = category.ItemTypeId;
        entity.DiscountGroupId = category.DiscountGroupId;
        entity.CategoryCodePrefix = category.CategoryCodePrefix?.Trim().ToUpperInvariant();
        entity.Description = category.Description?.Trim();
        entity.IsActive = category.IsActive;

        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("categories", ct);
        return Ok(ApiResponse<ItemCategory>.Ok(entity, "Category saved."));
    }

    [HttpDelete("categories/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteCategory(long id, CancellationToken ct)
    {
        var row = await _db.ItemCategories.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return NotFound(ApiResponse<object>.Fail("Category not found.", ErrorCodes.NotFound));
        row.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("categories", ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Category deleted."));
    }

    [HttpGet("units")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<UnitOfMeasure>>>> GetUnits(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<UnitOfMeasure>>.Ok(await _db.UnitsOfMeasure.AsNoTracking().OrderBy(u => u.Name).ToListAsync(ct)));

    [HttpPost("units")]
    public async Task<ActionResult<ApiResponse<UnitOfMeasure>>> UpsertUnit([FromBody] UnitOfMeasure unit, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(unit.Code) || string.IsNullOrWhiteSpace(unit.Name))
            throw new InvalidOperationException("Unit Code and Name are required.");
        if (unit.ConversionCount <= 0)
            throw new InvalidOperationException("Conversion count must be greater than zero.");

        var code = unit.Code.Trim().ToUpperInvariant();
        if (unit.ParentUnitId.HasValue && unit.ParentUnitId.Value == unit.Id && unit.Id > 0)
            throw new InvalidOperationException("A unit cannot be its own parent.");

        decimal computedBaseCount = unit.ConversionCount <= 0 ? 1m : unit.ConversionCount;
        if (unit.ParentUnitId.HasValue)
        {
            var parent = await _db.UnitsOfMeasure.AsNoTracking().FirstOrDefaultAsync(u => u.Id == unit.ParentUnitId.Value, ct)
                ?? throw new InvalidOperationException("Parent Unit not found.");
            computedBaseCount = computedBaseCount * (parent.BaseUnitCount > 0 ? parent.BaseUnitCount : 1m);
        }

        UnitOfMeasure entity = unit.Id > 0
            ? await _db.UnitsOfMeasure.FirstOrDefaultAsync(u => u.Id == unit.Id, ct) ?? throw new InvalidOperationException("Unit not found.")
            : new UnitOfMeasure();
        if (unit.Id == 0) _db.UnitsOfMeasure.Add(entity);

        entity.Code = code;
        entity.Name = unit.Name.Trim();
        entity.RegionalName = unit.RegionalName?.Trim();
        entity.UqcCode = string.IsNullOrWhiteSpace(unit.UqcCode) ? code : unit.UqcCode.Trim().ToUpperInvariant();
        entity.ParentUnitId = unit.ParentUnitId;
        entity.ConversionCount = unit.ConversionCount <= 0 ? 1m : unit.ConversionCount;
        entity.BaseUnitCount = computedBaseCount;
        entity.DecimalPlaces = unit.DecimalPlaces;
        entity.IsActive = unit.IsActive;

        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("units", ct);
        return Ok(ApiResponse<UnitOfMeasure>.Ok(entity, "Unit saved."));
    }

    [HttpDelete("units/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteUnit(long id, CancellationToken ct)
    {
        var row = await _db.UnitsOfMeasure.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return NotFound(ApiResponse<object>.Fail("Unit not found.", ErrorCodes.NotFound));
        row.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("units", ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Unit deleted."));
    }

    [HttpGet("cost-centres")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<CostCentre>>>> GetCostCentres(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<CostCentre>>.Ok(await _db.CostCentres.AsNoTracking().OrderBy(c => c.Name).ToListAsync(ct)));

    [HttpPost("cost-centres")]
    public async Task<ActionResult<ApiResponse<CostCentre>>> UpsertCostCentre([FromBody] CostCentre cc, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(cc.Code) || string.IsNullOrWhiteSpace(cc.Name))
            throw new InvalidOperationException("Cost Centre Code and Name are required.");
        CostCentre entity = cc.Id > 0
            ? await _db.CostCentres.FirstOrDefaultAsync(x => x.Id == cc.Id, ct) ?? throw new InvalidOperationException("Cost Centre not found.")
            : new CostCentre();
        if (cc.Id == 0) _db.CostCentres.Add(entity);
        entity.Code = cc.Code.Trim().ToUpperInvariant();
        entity.Name = cc.Name.Trim();
        entity.BranchId = cc.BranchId;
        entity.ParentCostCentreId = cc.ParentCostCentreId;
        entity.AllocationPercent = cc.AllocationPercent;
        entity.Description = cc.Description?.Trim();
        entity.IsActive = cc.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<CostCentre>.Ok(entity, "Cost Centre saved."));
    }

    [HttpDelete("cost-centres/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteCostCentre(long id, CancellationToken ct)
    {
        var row = await _db.CostCentres.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return NotFound(ApiResponse<object>.Fail("Cost Centre not found.", ErrorCodes.NotFound));
        row.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Cost Centre deleted."));
    }

    [HttpGet("transporters")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<Transporter>>>> GetTransporters(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<Transporter>>.Ok(await _db.Transporters.AsNoTracking().OrderBy(t => t.Name).ToListAsync(ct)));

    [HttpPost("transporters")]
    public async Task<ActionResult<ApiResponse<Transporter>>> UpsertTransporter([FromBody] Transporter t, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(t.Name)) throw new InvalidOperationException("Transporter Name is required.");
        Transporter entity = t.Id > 0
            ? await _db.Transporters.FirstOrDefaultAsync(x => x.Id == t.Id, ct) ?? throw new InvalidOperationException("Transporter not found.")
            : new Transporter();
        if (t.Id == 0) _db.Transporters.Add(entity);
        entity.Code = string.IsNullOrWhiteSpace(t.Code) ? $"TRN-{DateTime.UtcNow:HHmmss}" : t.Code.Trim().ToUpperInvariant();
        entity.Name = t.Name.Trim();
        entity.TransporterGstin = t.TransporterGstin?.Trim().ToUpperInvariant();
        entity.Pan = t.Pan?.Trim().ToUpperInvariant();
        entity.ContactPerson = t.ContactPerson?.Trim();
        entity.Phone = t.Phone?.Trim();
        entity.AddressLine1 = t.AddressLine1?.Trim();
        entity.VehicleNumber = t.VehicleNumber?.Trim().ToUpperInvariant();
        entity.CreditDays = t.CreditDays;
        entity.IsActive = t.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<Transporter>.Ok(entity, "Transporter saved."));
    }

    [HttpDelete("transporters/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteTransporter(long id, CancellationToken ct)
    {
        var row = await _db.Transporters.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return NotFound(ApiResponse<object>.Fail("Transporter not found.", ErrorCodes.NotFound));
        row.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Transporter deleted."));
    }

    // --- Inventory Attribute & Tax/HSN Masters (Settings-Controlled Visibility) ---
    [HttpGet("sub-categories")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ItemSubCategory>>>> GetSubCategories(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ItemSubCategory>>.Ok(await _db.ItemSubCategories.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct)));

    [HttpPost("sub-categories")]
    public async Task<ActionResult<ApiResponse<ItemSubCategory>>> UpsertSubCategory([FromBody] ItemSubCategory sub, CancellationToken ct)
    {
        if (sub.CategoryId <= 0 || string.IsNullOrWhiteSpace(sub.Code) || string.IsNullOrWhiteSpace(sub.Name))
            throw new InvalidOperationException("Parent Category, Sub-Category Code and Name are required.");
        ItemSubCategory entity = sub.Id > 0
            ? await _db.ItemSubCategories.FirstOrDefaultAsync(x => x.Id == sub.Id, ct) ?? throw new InvalidOperationException("Sub-Category not found.")
            : new ItemSubCategory();
        if (sub.Id == 0) _db.ItemSubCategories.Add(entity);
        entity.CategoryId = sub.CategoryId;
        entity.Code = sub.Code.Trim().ToUpperInvariant();
        entity.Name = sub.Name.Trim();
        entity.RegionalName = sub.RegionalName?.Trim();
        entity.Description = sub.Description?.Trim();
        entity.IsActive = sub.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ItemSubCategory>.Ok(entity, "Sub-Category saved."));
    }

    [HttpDelete("sub-categories/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteSubCategory(long id, CancellationToken ct)
    {
        var row = await _db.ItemSubCategories.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return NotFound(ApiResponse<object>.Fail("Sub-Category not found.", ErrorCodes.NotFound));
        row.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Sub-Category deleted."));
    }

    [HttpGet("discount-groups")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ItemDiscountGroup>>>> GetDiscountGroups(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ItemDiscountGroup>>.Ok(await _db.ItemDiscountGroups.AsNoTracking().OrderBy(x => x.DiscountPercent).ToListAsync(ct)));

    [HttpPost("discount-groups")]
    public async Task<ActionResult<ApiResponse<ItemDiscountGroup>>> UpsertDiscountGroup([FromBody] ItemDiscountGroup req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Code) || string.IsNullOrWhiteSpace(req.Name))
            throw new InvalidOperationException("Discount Group Code and Name are required.");
        if (req.DiscountPercent < 0 || req.DiscountPercent > 100)
            throw new InvalidOperationException("Discount percentage must be between 0 and 100.");
        var entity = req.Id > 0
            ? await _db.ItemDiscountGroups.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Discount Group not found.")
            : new ItemDiscountGroup();
        if (req.Id == 0) _db.ItemDiscountGroups.Add(entity);
        entity.Code = req.Code.Trim().ToUpperInvariant();
        entity.Name = req.Name.Trim();
        entity.RegionalName = req.RegionalName?.Trim();
        entity.DiscountPercent = req.DiscountPercent;
        entity.Description = req.Description?.Trim();
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ItemDiscountGroup>.Ok(entity, "Discount Group saved."));
    }

    [HttpDelete("discount-groups/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteDiscountGroup(long id, CancellationToken ct)
    {
        var row = await _db.ItemDiscountGroups.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return NotFound(ApiResponse<object>.Fail("Discount Group not found.", ErrorCodes.NotFound));
        row.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Discount Group deleted."));
    }

    [HttpGet("material-types")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ItemMaterialType>>>> GetMaterialTypes(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ItemMaterialType>>.Ok(await _db.ItemMaterialTypes.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct)));

    [HttpPost("material-types")]
    public async Task<ActionResult<ApiResponse<ItemMaterialType>>> UpsertMaterialType([FromBody] ItemMaterialType req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Code) || string.IsNullOrWhiteSpace(req.Name))
            throw new InvalidOperationException("Material Type Code and Name are required.");
        var entity = req.Id > 0
            ? await _db.ItemMaterialTypes.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Material Type not found.")
            : new ItemMaterialType();
        if (req.Id == 0) _db.ItemMaterialTypes.Add(entity);
        entity.Code = req.Code.Trim().ToUpperInvariant();
        entity.Name = req.Name.Trim();
        entity.RegionalName = req.RegionalName?.Trim();
        entity.IsFinishedGood = req.IsFinishedGood;
        entity.IsRawMaterial = req.IsRawMaterial;
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ItemMaterialType>.Ok(entity, "Material Type saved."));
    }

    [HttpGet("brands")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<Brand>>>> GetBrands(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<Brand>>.Ok(await _db.Brands.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct)));

    [HttpPost("brands")]
    public async Task<ActionResult<ApiResponse<Brand>>> UpsertBrand([FromBody] Brand brand, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(brand.Code) || string.IsNullOrWhiteSpace(brand.Name))
            throw new InvalidOperationException("Brand Code and Name are required.");
        Brand entity = brand.Id > 0
            ? await _db.Brands.FirstOrDefaultAsync(x => x.Id == brand.Id, ct) ?? throw new InvalidOperationException("Brand not found.")
            : new Brand();
        if (brand.Id == 0) _db.Brands.Add(entity);
        entity.Code = brand.Code.Trim().ToUpperInvariant();
        entity.Name = brand.Name.Trim();
        entity.RegionalName = brand.RegionalName?.Trim();
        entity.Description = brand.Description?.Trim();
        entity.DefaultDiscountGroupId = brand.DefaultDiscountGroupId;
        entity.IsActive = brand.IsActive;
        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("brands", ct);
        return Ok(ApiResponse<Brand>.Ok(entity, "Brand saved."));
    }

    [HttpDelete("brands/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteBrand(long id, CancellationToken ct)
    {
        var row = await _db.Brands.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return NotFound(ApiResponse<object>.Fail("Brand not found.", ErrorCodes.NotFound));
        row.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("brands", ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Brand deleted."));
    }

    [HttpGet("colours")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ItemColour>>>> GetColours(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ItemColour>>.Ok(await _db.ItemColours.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct)));

    [HttpPost("colours")]
    public async Task<ActionResult<ApiResponse<ItemColour>>> UpsertColour([FromBody] ItemColour colour, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(colour.Code) || string.IsNullOrWhiteSpace(colour.Name))
            throw new InvalidOperationException("Colour Code and Name are required.");
        ItemColour entity = colour.Id > 0
            ? await _db.ItemColours.FirstOrDefaultAsync(x => x.Id == colour.Id, ct) ?? throw new InvalidOperationException("Colour not found.")
            : new ItemColour();
        if (colour.Id == 0) _db.ItemColours.Add(entity);
        entity.Code = colour.Code.Trim().ToUpperInvariant();
        entity.Name = colour.Name.Trim();
        entity.HexCode = colour.HexCode?.Trim();
        entity.IsActive = colour.IsActive;
        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("colours", ct);
        return Ok(ApiResponse<ItemColour>.Ok(entity, "Colour saved."));
    }

    [HttpDelete("colours/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteColour(long id, CancellationToken ct)
    {
        var row = await _db.ItemColours.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return NotFound(ApiResponse<object>.Fail("Colour not found.", ErrorCodes.NotFound));
        row.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("colours", ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Colour deleted."));
    }

    [HttpGet("sizes")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ItemSize>>>> GetSizes(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ItemSize>>.Ok(await _db.ItemSizes.AsNoTracking().OrderBy(x => x.SortOrder).ThenBy(x => x.Name).ToListAsync(ct)));

    [HttpPost("sizes")]
    public async Task<ActionResult<ApiResponse<ItemSize>>> UpsertSize([FromBody] ItemSize size, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(size.Code) || string.IsNullOrWhiteSpace(size.Name))
            throw new InvalidOperationException("Size Code and Name are required.");
        ItemSize entity = size.Id > 0
            ? await _db.ItemSizes.FirstOrDefaultAsync(x => x.Id == size.Id, ct) ?? throw new InvalidOperationException("Size not found.")
            : new ItemSize();
        if (size.Id == 0) _db.ItemSizes.Add(entity);
        entity.Code = size.Code.Trim().ToUpperInvariant();
        entity.Name = size.Name.Trim();
        entity.SortOrder = size.SortOrder;
        entity.IsActive = size.IsActive;
        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("sizes", ct);
        return Ok(ApiResponse<ItemSize>.Ok(entity, "Size saved."));
    }

    [HttpDelete("sizes/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteSize(long id, CancellationToken ct)
    {
        var row = await _db.ItemSizes.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return NotFound(ApiResponse<object>.Fail("Size not found.", ErrorCodes.NotFound));
        row.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("sizes", ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Size deleted."));
    }

    [HttpGet("designs")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ItemDesign>>>> GetDesigns(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ItemDesign>>.Ok(await _db.ItemDesigns.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct)));

    [HttpPost("designs")]
    public async Task<ActionResult<ApiResponse<ItemDesign>>> UpsertDesign([FromBody] ItemDesign design, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(design.Code) || string.IsNullOrWhiteSpace(design.Name))
            throw new InvalidOperationException("Design Code and Name are required.");
        ItemDesign entity = design.Id > 0
            ? await _db.ItemDesigns.FirstOrDefaultAsync(x => x.Id == design.Id, ct) ?? throw new InvalidOperationException("Design not found.")
            : new ItemDesign();
        if (design.Id == 0) _db.ItemDesigns.Add(entity);
        entity.Code = design.Code.Trim().ToUpperInvariant();
        entity.Name = design.Name.Trim();
        entity.IsActive = design.IsActive;
        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("designs", ct);
        return Ok(ApiResponse<ItemDesign>.Ok(entity, "Design saved."));
    }

    [HttpDelete("designs/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteDesign(long id, CancellationToken ct)
    {
        var row = await _db.ItemDesigns.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return NotFound(ApiResponse<object>.Fail("Design not found.", ErrorCodes.NotFound));
        row.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("designs", ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Design deleted."));
    }

    [HttpGet("racks")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ItemRack>>>> GetRacks(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ItemRack>>.Ok(await _db.ItemRacks.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct)));

    [HttpPost("racks")]
    public async Task<ActionResult<ApiResponse<ItemRack>>> UpsertRack([FromBody] ItemRack rack, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rack.Code) || string.IsNullOrWhiteSpace(rack.Name))
            throw new InvalidOperationException("Rack Code and Name are required.");
        ItemRack entity = rack.Id > 0
            ? await _db.ItemRacks.FirstOrDefaultAsync(x => x.Id == rack.Id, ct) ?? throw new InvalidOperationException("Rack not found.")
            : new ItemRack();
        if (rack.Id == 0) _db.ItemRacks.Add(entity);
        entity.BranchId = rack.BranchId;
        entity.GodownId = rack.GodownId;
        entity.Code = rack.Code.Trim().ToUpperInvariant();
        entity.Name = rack.Name.Trim();
        entity.RowsCount = rack.RowsCount <= 0 ? 1 : rack.RowsCount;
        entity.Description = rack.Description?.Trim();
        entity.IsActive = rack.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ItemRack>.Ok(entity, "Rack saved."));
    }

    [HttpDelete("racks/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteRack(long id, CancellationToken ct)
    {
        var row = await _db.ItemRacks.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return NotFound(ApiResponse<object>.Fail("Rack not found.", ErrorCodes.NotFound));
        row.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Rack deleted."));
    }

    [HttpGet("hsn-codes")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<HsnCode>>>> GetHsnCodes(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<HsnCode>>.Ok(await _db.HsnCodes.AsNoTracking().OrderBy(x => x.Code).ToListAsync(ct)));

    [HttpPost("hsn-codes")]
    public async Task<ActionResult<ApiResponse<HsnCode>>> UpsertHsnCode([FromBody] HsnCode hsn, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(hsn.Code) || string.IsNullOrWhiteSpace(hsn.Description))
            throw new InvalidOperationException("HSN Code and Description are required.");
        HsnCode entity = hsn.Id > 0
            ? await _db.HsnCodes.FirstOrDefaultAsync(x => x.Id == hsn.Id, ct) ?? throw new InvalidOperationException("HSN Code not found.")
            : new HsnCode();
        if (hsn.Id == 0) _db.HsnCodes.Add(entity);
        entity.Code = hsn.Code.Trim().ToUpperInvariant();
        entity.Description = hsn.Description.Trim();
        entity.DefaultTaxMasterId = hsn.DefaultTaxMasterId;
        entity.DefaultCessMasterId = hsn.DefaultCessMasterId;
        entity.IsActive = hsn.IsActive;
        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("hsncodes", ct);
        return Ok(ApiResponse<HsnCode>.Ok(entity, "HSN Code saved."));
    }

    [HttpDelete("hsn-codes/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteHsnCode(long id, CancellationToken ct)
    {
        var row = await _db.HsnCodes.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return NotFound(ApiResponse<object>.Fail("HSN Code not found.", ErrorCodes.NotFound));
        row.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("hsncodes", ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "HSN Code deleted."));
    }

    [HttpGet("taxes")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<TaxMaster>>>> GetTaxMasters(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<TaxMaster>>.Ok(await _db.TaxMasters.AsNoTracking().OrderBy(t => t.TotalRatePercent).ToListAsync(ct)));

    [HttpPost("taxes")]
    public async Task<ActionResult<ApiResponse<TaxMaster>>> UpsertTaxMaster([FromBody] TaxMaster tax, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(tax.Code) || string.IsNullOrWhiteSpace(tax.Name))
            throw new InvalidOperationException("Tax Code and Name are required.");
        TaxMaster entity = tax.Id > 0
            ? await _db.TaxMasters.FirstOrDefaultAsync(x => x.Id == tax.Id, ct) ?? throw new InvalidOperationException("Tax slab not found.")
            : new TaxMaster();
        if (tax.Id == 0) _db.TaxMasters.Add(entity);
        entity.Code = tax.Code.Trim().ToUpperInvariant();
        entity.Name = tax.Name.Trim();
        entity.TotalRatePercent = tax.TotalRatePercent;
        entity.CgstPercent = tax.CgstPercent > 0 || tax.TotalRatePercent == 0 ? tax.CgstPercent : tax.TotalRatePercent / 2m;
        entity.SgstPercent = tax.SgstPercent > 0 || tax.TotalRatePercent == 0 ? tax.SgstPercent : tax.TotalRatePercent / 2m;
        entity.IgstPercent = tax.IgstPercent > 0 || tax.TotalRatePercent == 0 ? tax.IgstPercent : tax.TotalRatePercent;
        entity.IsActive = tax.IsActive;
        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("taxes", ct);
        return Ok(ApiResponse<TaxMaster>.Ok(entity, "Tax slab saved."));
    }

    [HttpDelete("taxes/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteTaxMaster(long id, CancellationToken ct)
    {
        var row = await _db.TaxMasters.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return NotFound(ApiResponse<object>.Fail("Tax slab not found.", ErrorCodes.NotFound));
        row.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        await _syncService.BumpEntityVersionAsync("taxes", ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Tax slab deleted."));
    }

    [HttpGet("cesses")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<CessMaster>>>> GetCessMasters(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<CessMaster>>.Ok(await _db.CessMasters.AsNoTracking().OrderBy(c => c.Name).ToListAsync(ct)));

    [HttpPost("cesses")]
    public async Task<ActionResult<ApiResponse<CessMaster>>> UpsertCessMaster([FromBody] CessMaster cess, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(cess.Code) || string.IsNullOrWhiteSpace(cess.Name))
            throw new InvalidOperationException("Cess Code and Name are required.");
        CessMaster entity = cess.Id > 0
            ? await _db.CessMasters.FirstOrDefaultAsync(x => x.Id == cess.Id, ct) ?? throw new InvalidOperationException("Cess not found.")
            : new CessMaster();
        if (cess.Id == 0) _db.CessMasters.Add(entity);
        entity.Code = cess.Code.Trim().ToUpperInvariant();
        entity.Name = cess.Name.Trim();
        entity.CalculationType = cess.CalculationType;
        entity.RatePercent = cess.RatePercent;
        entity.FixedAmountPerUnit = cess.FixedAmountPerUnit;
        entity.IsCigaretteCess = cess.IsCigaretteCess;
        entity.IsActive = cess.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<CessMaster>.Ok(entity, "Cess saved."));
    }

    [HttpDelete("cesses/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteCessMaster(long id, CancellationToken ct)
    {
        var row = await _db.CessMasters.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return NotFound(ApiResponse<object>.Fail("Cess not found.", ErrorCodes.NotFound));
        row.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Cess deleted."));
    }

    [HttpGet("item-types")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ItemType>>>> GetItemTypes(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ItemType>>.Ok(await _db.ItemTypes.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct)));

    [HttpPost("item-types")]
    public async Task<ActionResult<ApiResponse<ItemType>>> UpsertItemType([FromBody] ItemType itemType, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(itemType.Code) || string.IsNullOrWhiteSpace(itemType.Name))
            throw new InvalidOperationException("Item Type Code and Name are required.");
        ItemType entity = itemType.Id > 0
            ? await _db.ItemTypes.FirstOrDefaultAsync(x => x.Id == itemType.Id, ct) ?? throw new InvalidOperationException("Item Type not found.")
            : new ItemType();
        if (itemType.Id == 0) _db.ItemTypes.Add(entity);
        entity.Code = itemType.Code.Trim().ToUpperInvariant();
        entity.Name = itemType.Name.Trim();
        entity.TrackInventory = itemType.TrackInventory;
        entity.ProfileKind = string.IsNullOrWhiteSpace(itemType.ProfileKind) ? "Standard" : itemType.ProfileKind.Trim();
        entity.IsActive = itemType.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ItemType>.Ok(entity, "Item Type saved."));
    }

    [HttpDelete("item-types/{id:long}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteItemType(long id, CancellationToken ct)
    {
        var row = await _db.ItemTypes.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return NotFound(ApiResponse<object>.Fail("Item Type not found.", ErrorCodes.NotFound));
        row.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<object>.Ok(new { id }, "Item Type deleted."));
    }
}
