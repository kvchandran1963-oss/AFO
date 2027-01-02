using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Models;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;
using System.Globalization;
using System.Text.Json;

namespace Ofa.Api.Controllers;

public sealed record DataImportRequest(List<Dictionary<string, JsonElement>> Rows);
public sealed record DataImportRowError(int RowNumber, string Message);
public sealed record DataImportResult(int TotalRows, int ImportedCount, int FailedCount, List<DataImportRowError> Errors);

[ApiController]
[Route("api/data-exchange")]
[Authorize]
public sealed class DataExchangeController : ControllerBase
{
    private readonly TenantDbContext _db;
    private readonly ITransactionService _txService;
    private readonly ITenantContext _tenantContext;
    private readonly IMasterSyncService _syncService;

    public DataExchangeController(
        TenantDbContext db,
        ITransactionService txService,
        ITenantContext tenantContext,
        IMasterSyncService syncService)
    {
        _db = db;
        _txService = txService;
        _tenantContext = tenantContext;
        _syncService = syncService;
    }

    [HttpGet("export/{kind}")]
    public async Task<ActionResult<ApiResponse<object>>> ExportAll(string kind, CancellationToken ct)
    {
        var key = kind.Trim().ToLowerInvariant();
        switch (key)
        {
            case "items":
            {
                var cats = await _db.ItemCategories.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name, ct);
                var brands = await _db.Brands.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name, ct);
                var units = await _db.UnitsOfMeasure.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Code, ct);
                var taxes = await _db.TaxMasters.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name, ct);
                var types = await _db.ItemTypes.AsNoTracking().ToDictionaryAsync(x => x.Id, x => new { x.Name, x.ProfileKind }, ct);
                var list = await _db.Items.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct);
                var rows = list.Select(i =>
                {
                    Dictionary<string, string> attrs = new();
                    if (!string.IsNullOrWhiteSpace(i.ProfileAttributesJson))
                    {
                        try { attrs = JsonSerializer.Deserialize<Dictionary<string, string>>(i.ProfileAttributesJson) ?? new(); } catch { }
                    }
                    var t = i.ItemTypeId.HasValue ? types.GetValueOrDefault(i.ItemTypeId.Value) : null;
                    return new
                    {
                        code = i.Code,
                        name = i.Name,
                        barcode = i.Barcode,
                        hsnCode = i.HsnCode,
                        itemType = t?.Name ?? "",
                        profileKind = t?.ProfileKind ?? "Standard",
                        category = cats.GetValueOrDefault(i.CategoryId, ""),
                        brand = i.BrandId.HasValue ? brands.GetValueOrDefault(i.BrandId.Value, "") : "",
                        unit = units.GetValueOrDefault(i.BaseUnitId, ""),
                        taxSlab = i.TaxMasterId.HasValue ? taxes.GetValueOrDefault(i.TaxMasterId.Value, "") : "",
                        purchaseRate = i.PurchaseRate,
                        landingCost = i.LandingCost,
                        salesRate = i.SalesRate,
                        wholesaleRate = i.WholesaleRate,
                        specialRate = i.SpecialRate,
                        mrp = i.Mrp,
                        openingStockQty = i.OpeningStockQty,
                        reorderLevel = i.ReorderLevel,
                        modelYear = attrs.GetValueOrDefault("modelYear", ""),
                        registrationNo = attrs.GetValueOrDefault("registrationNo", ""),
                        chassisNo = attrs.GetValueOrDefault("chassisNo", ""),
                        engineNo = attrs.GetValueOrDefault("engineNo", ""),
                        fuelType = attrs.GetValueOrDefault("fuelType", ""),
                        storageTemp = attrs.GetValueOrDefault("storageTemp", ""),
                        scheduleType = attrs.GetValueOrDefault("scheduleType", ""),
                        composition = attrs.GetValueOrDefault("composition", ""),
                        isActive = i.IsActive
                    };
                }).ToList();
                return Ok(ApiResponse<object>.Ok(rows));
            }
            case "customers":
            {
                var rows = await _db.Customers.AsNoTracking().OrderBy(x => x.Name)
                    .Select(c => new
                    {
                        code = c.Code,
                        name = c.Name,
                        phone = c.Phone,
                        whatsappNumber = c.WhatsAppNumber,
                        email = c.Email,
                        gstin = c.Gstin,
                        pan = c.Pan,
                        stateCode = c.StateCode,
                        city = c.City,
                        pinCode = c.PinCode,
                        addressLine1 = c.AddressLine1,
                        openingBalance = c.OpeningBalance,
                        openingBalanceType = c.OpeningBalanceType,
                        creditDays = c.CreditDays,
                        creditLimit = c.CreditLimit,
                        priceTier = c.PriceTier,
                        isActive = c.IsActive
                    }).ToListAsync(ct);
                return Ok(ApiResponse<object>.Ok(rows));
            }
            case "suppliers":
            {
                var rows = await _db.Suppliers.AsNoTracking().OrderBy(x => x.Name)
                    .Select(s => new
                    {
                        code = s.Code,
                        name = s.Name,
                        phone = s.Phone,
                        email = s.Email,
                        gstin = s.Gstin,
                        pan = s.Pan,
                        stateCode = s.StateCode,
                        city = s.City,
                        pinCode = s.PinCode,
                        addressLine1 = s.AddressLine1,
                        bankName = s.BankName,
                        bankAccountNo = s.BankAccountNo,
                        ifscCode = s.IfscCode,
                        openingBalance = s.OpeningBalance,
                        openingBalanceType = s.OpeningBalanceType,
                        creditDays = s.CreditDays,
                        creditLimit = s.CreditLimit,
                        isActive = s.IsActive
                    }).ToListAsync(ct);
                return Ok(ApiResponse<object>.Ok(rows));
            }
            case "units":
                return Ok(ApiResponse<object>.Ok(await _db.UnitsOfMeasure.AsNoTracking().OrderBy(x => x.Code)
                    .Select(u => new { code = u.Code, name = u.Name, decimalPlaces = u.DecimalPlaces, isActive = u.IsActive }).ToListAsync(ct)));
            case "taxes":
                return Ok(ApiResponse<object>.Ok(await _db.TaxMasters.AsNoTracking().OrderBy(x => x.Name)
                    .Select(t => new { name = t.Name, ratePercent = t.TotalRatePercent, cgstPercent = t.CgstPercent, sgstPercent = t.SgstPercent, igstPercent = t.IgstPercent, isActive = t.IsActive }).ToListAsync(ct)));
            case "categories":
                return Ok(ApiResponse<object>.Ok(await _db.ItemCategories.AsNoTracking().OrderBy(x => x.Name)
                    .Select(c => new { code = c.Code, name = c.Name, isActive = c.IsActive }).ToListAsync(ct)));
            case "brands":
                return Ok(ApiResponse<object>.Ok(await _db.Brands.AsNoTracking().OrderBy(x => x.Name)
                    .Select(b => new { code = b.Code, name = b.Name, isActive = b.IsActive }).ToListAsync(ct)));
            case "godowns":
                return Ok(ApiResponse<object>.Ok(await _db.Godowns.AsNoTracking().OrderBy(x => x.Name)
                    .Select(g => new { code = g.Code, name = g.Name, branchId = g.BranchId, isActive = g.IsActive }).ToListAsync(ct)));
            case "accounts":
            {
                var grps = await _db.LedgerGroups.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name, ct);
                var list = await _db.Ledgers.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct);
                var rows = list.Select(l => new
                {
                    code = l.Code,
                    name = l.Name,
                    group = grps.GetValueOrDefault(l.LedgerGroupId, ""),
                    openingBalance = l.OpeningBalance,
                    openingBalanceType = l.OpeningBalanceType,
                    gstin = l.Gstin,
                    stateCode = l.StateCode,
                    phone = l.Phone,
                    email = l.Email
                }).ToList();
                return Ok(ApiResponse<object>.Ok(rows));
            }
            case "sales":
            {
                var custs = await _db.Customers.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name, ct);
                var items = await _db.Items.AsNoTracking().ToDictionaryAsync(x => x.Id, x => new { x.Code, x.Name }, ct);
                var invoices = await _db.SalesInvoices.AsNoTracking().Include(x => x.Lines).OrderByDescending(x => x.InvoiceDate).ThenByDescending(x => x.Id).Take(2000).ToListAsync(ct);
                var rows = invoices.SelectMany(inv => inv.Lines.Select(l => new
                {
                    invoiceNumber = inv.InvoiceNumber,
                    invoiceDate = inv.InvoiceDate.ToString("yyyy-MM-dd"),
                    customer = custs.GetValueOrDefault(inv.CustomerId, inv.BillingName ?? ""),
                    paymentMode = inv.PaymentMode,
                    itemCode = items.GetValueOrDefault(l.ItemId)?.Code ?? "",
                    itemName = items.GetValueOrDefault(l.ItemId)?.Name ?? "",
                    quantity = l.Quantity,
                    unitPrice = l.UnitPrice,
                    discountPercent = l.DiscountPercent,
                    taxPercent = l.GstPercent,
                    lineTotal = l.LineTotal,
                    grandTotal = inv.GrandTotal
                })).ToList();
                return Ok(ApiResponse<object>.Ok(rows));
            }
            case "purchases":
            {
                var sups = await _db.Suppliers.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name, ct);
                var items = await _db.Items.AsNoTracking().ToDictionaryAsync(x => x.Id, x => new { x.Code, x.Name }, ct);
                var bills = await _db.PurchaseInvoices.AsNoTracking().Include(x => x.Lines).OrderByDescending(x => x.BillDate).ThenByDescending(x => x.Id).Take(2000).ToListAsync(ct);
                var rows = bills.SelectMany(b => b.Lines.Select(l => new
                {
                    billNumber = b.BillNumber,
                    supplierInvoiceNo = b.SupplierInvoiceNo,
                    billDate = b.BillDate.ToString("yyyy-MM-dd"),
                    supplier = sups.GetValueOrDefault(b.SupplierId, ""),
                    paymentMode = b.PaymentMode,
                    itemCode = items.GetValueOrDefault(l.ItemId)?.Code ?? "",
                    itemName = items.GetValueOrDefault(l.ItemId)?.Name ?? "",
                    quantity = l.Quantity,
                    purchaseRate = l.PurchaseRate,
                    mrp = l.Mrp,
                    salesRate = l.SalesRate,
                    batchNo = l.BatchNo,
                    lineTotal = l.LineTotal,
                    grandTotal = b.GrandTotal
                })).ToList();
                return Ok(ApiResponse<object>.Ok(rows));
            }
            case "vouchers":
            {
                var ledgers = await _db.Ledgers.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name, ct);
                var vouchers = await _db.Vouchers.AsNoTracking().Include(x => x.Lines).OrderByDescending(x => x.VoucherDate).ThenByDescending(x => x.Id).Take(2000).ToListAsync(ct);
                var rows = vouchers.SelectMany(v => v.Lines.Select(l => new
                {
                    voucherNumber = v.VoucherNumber,
                    voucherType = v.VoucherType.ToString(),
                    voucherDate = v.VoucherDate.ToString("yyyy-MM-dd"),
                    referenceNumber = v.ReferenceNumber,
                    ledger = ledgers.GetValueOrDefault(l.LedgerId, ""),
                    debitAmount = l.DebitAmount,
                    creditAmount = l.CreditAmount,
                    narration = l.LineNarration ?? v.Narration
                })).ToList();
                return Ok(ApiResponse<object>.Ok(rows));
            }
            default:
                throw new InvalidOperationException($"Unsupported export kind '{kind}'.");
        }
    }

    [HttpPost("import/{kind}")]
    public async Task<ActionResult<ApiResponse<DataImportResult>>> ImportRows(string kind, [FromBody] DataImportRequest req, CancellationToken ct)
    {
        if (req.Rows is null || req.Rows.Count == 0)
            throw new InvalidOperationException("No rows provided to import.");

        var key = kind.Trim().ToLowerInvariant();
        var errors = new List<DataImportRowError>();
        var imported = 0;

        switch (key)
        {
            case "units":
            {
                for (var i = 0; i < req.Rows.Count; i++)
                {
                    var r = req.Rows[i];
                    var code = Str(r, "code", "Code");
                    var name = Str(r, "name", "Name");
                    if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
                    { errors.Add(new(i + 2, "Code and Name are required.")); continue; }

                    var existing = await _db.UnitsOfMeasure.FirstOrDefaultAsync(x => x.Code.ToLower() == code.ToLower(), ct);
                    if (existing is null)
                    {
                        _db.UnitsOfMeasure.Add(new UnitOfMeasure { Code = code, Name = name, DecimalPlaces = (int)Dec(r, "decimalPlaces", "DecimalPlaces"), IsActive = Bool(r, true, "isActive", "IsActive") });
                    }
                    else
                    {
                        existing.Name = name;
                        existing.DecimalPlaces = (int)Dec(r, "decimalPlaces", "DecimalPlaces");
                    }
                    imported++;
                }
                await _db.SaveChangesAsync(ct);
                await _syncService.BumpEntityVersionAsync("units", ct);
                break;
            }
            case "taxes":
            {
                for (var i = 0; i < req.Rows.Count; i++)
                {
                    var r = req.Rows[i];
                    var name = Str(r, "name", "Name", "taxName");
                    if (string.IsNullOrWhiteSpace(name)) { errors.Add(new(i + 2, "Tax Name is required.")); continue; }
                    var rate = Dec(r, "ratePercent", "RatePercent", "rate", "gstPercent");
                    var cgst = Dec(r, "cgstPercent", "CgstPercent");
                    var sgst = Dec(r, "sgstPercent", "SgstPercent");
                    var igst = Dec(r, "igstPercent", "IgstPercent");
                    if (rate > 0 && cgst == 0 && sgst == 0) { cgst = rate / 2m; sgst = rate / 2m; }
                    if (rate > 0 && igst == 0) igst = rate;

                    var existing = await _db.TaxMasters.FirstOrDefaultAsync(x => x.Name.ToLower() == name.ToLower(), ct);
                    if (existing is null)
                    {
                        _db.TaxMasters.Add(new TaxMaster { Code = $"TAX-{i + 1:D2}", Name = name, TotalRatePercent = rate, CgstPercent = cgst, SgstPercent = sgst, IgstPercent = igst, IsActive = Bool(r, true, "isActive", "IsActive") });
                    }
                    else
                    {
                        existing.TotalRatePercent = rate; existing.CgstPercent = cgst; existing.SgstPercent = sgst; existing.IgstPercent = igst;
                    }
                    imported++;
                }
                await _db.SaveChangesAsync(ct);
                await _syncService.BumpEntityVersionAsync("taxes", ct);
                break;
            }
            case "categories":
            {
                for (var i = 0; i < req.Rows.Count; i++)
                {
                    var r = req.Rows[i];
                    var name = Str(r, "name", "Name");
                    var code = Str(r, "code", "Code");
                    if (string.IsNullOrWhiteSpace(name)) { errors.Add(new(i + 2, "Category Name is required.")); continue; }
                    if (string.IsNullOrWhiteSpace(code)) code = $"CAT-{i + 1:D3}";

                    var existing = await _db.ItemCategories.FirstOrDefaultAsync(x => x.Code.ToLower() == code.ToLower() || x.Name.ToLower() == name.ToLower(), ct);
                    if (existing is null)
                        _db.ItemCategories.Add(new ItemCategory { Code = code, Name = name, IsActive = Bool(r, true, "isActive", "IsActive") });
                    else
                        existing.Name = name;
                    imported++;
                }
                await _db.SaveChangesAsync(ct);
                await _syncService.BumpEntityVersionAsync("categories", ct);
                break;
            }
            case "brands":
            {
                for (var i = 0; i < req.Rows.Count; i++)
                {
                    var r = req.Rows[i];
                    var name = Str(r, "name", "Name");
                    var code = Str(r, "code", "Code");
                    if (string.IsNullOrWhiteSpace(name)) { errors.Add(new(i + 2, "Brand Name is required.")); continue; }
                    if (string.IsNullOrWhiteSpace(code)) code = $"BRD-{i + 1:D3}";

                    var existing = await _db.Brands.FirstOrDefaultAsync(x => x.Code.ToLower() == code.ToLower() || x.Name.ToLower() == name.ToLower(), ct);
                    if (existing is null)
                        _db.Brands.Add(new Brand { Code = code, Name = name, IsActive = Bool(r, true, "isActive", "IsActive") });
                    else
                        existing.Name = name;
                    imported++;
                }
                await _db.SaveChangesAsync(ct);
                await _syncService.BumpEntityVersionAsync("brands", ct);
                break;
            }
            case "godowns":
            {
                var defBranch = await _db.Branches.Select(b => b.Id).FirstOrDefaultAsync(ct);
                if (defBranch == 0) defBranch = 1;
                for (var i = 0; i < req.Rows.Count; i++)
                {
                    var r = req.Rows[i];
                    var name = Str(r, "name", "Name");
                    var code = Str(r, "code", "Code");
                    if (string.IsNullOrWhiteSpace(name)) { errors.Add(new(i + 2, "Godown Name is required.")); continue; }
                    if (string.IsNullOrWhiteSpace(code)) code = $"GDN-{i + 1:D3}";

                    var existing = await _db.Godowns.FirstOrDefaultAsync(x => x.Code.ToLower() == code.ToLower() || x.Name.ToLower() == name.ToLower(), ct);
                    if (existing is null)
                        _db.Godowns.Add(new Godown { BranchId = defBranch, Code = code, Name = name, IsActive = Bool(r, true, "isActive", "IsActive") });
                    else
                        existing.Name = name;
                    imported++;
                }
                await _db.SaveChangesAsync(ct);
                break;
            }
            case "customers":
            {
                var defBranch = await _db.Branches.Select(b => b.Id).FirstOrDefaultAsync(ct);
                for (var i = 0; i < req.Rows.Count; i++)
                {
                    var r = req.Rows[i];
                    var name = Str(r, "name", "Name", "customerName");
                    if (string.IsNullOrWhiteSpace(name)) { errors.Add(new(i + 2, "Customer Name is required.")); continue; }
                    var code = Str(r, "code", "Code", "customerCode");
                    if (string.IsNullOrWhiteSpace(code)) code = $"CUST-{DateTime.UtcNow.Ticks % 100000}-{i}";
                    var stateCode = Str(r, "stateCode", "StateCode");
                    if (string.IsNullOrWhiteSpace(stateCode)) stateCode = "32";

                    var existing = await _db.Customers.FirstOrDefaultAsync(x => x.Code.ToLower() == code.ToLower(), ct);
                    if (existing is null)
                    {
                        _db.Customers.Add(new Customer
                        {
                            BranchId = defBranch > 0 ? defBranch : 1,
                            Code = code,
                            Name = name,
                            Phone = Str(r, "phone", "Phone", "mobile"),
                            WhatsAppNumber = Str(r, "whatsappNumber", "WhatsappNumber", "whatsapp"),
                            Email = Str(r, "email", "Email"),
                            Gstin = Str(r, "gstin", "Gstin"),
                            Pan = Str(r, "pan", "Pan"),
                            StateCode = stateCode,
                            City = Str(r, "city", "City"),
                            PinCode = Str(r, "pinCode", "PinCode"),
                            AddressLine1 = Str(r, "addressLine1", "AddressLine1", "address"),
                            OpeningBalance = Dec(r, "openingBalance", "OpeningBalance"),
                            OpeningBalanceType = Str(r, "openingBalanceType", "OpeningBalanceType") is { Length: > 0 } obt ? obt : "Dr",
                            CreditDays = (int)Dec(r, "creditDays", "CreditDays"),
                            CreditLimit = Dec(r, "creditLimit", "CreditLimit"),
                            PriceTier = Str(r, "priceTier", "PriceTier") is { Length: > 0 } pt ? pt : "SalesRate",
                            IsActive = Bool(r, true, "isActive", "IsActive")
                        });
                    }
                    else
                    {
                        existing.Name = name;
                        existing.Phone = Str(r, "phone", "Phone", "mobile") ?? existing.Phone;
                        existing.Gstin = Str(r, "gstin", "Gstin") ?? existing.Gstin;
                        existing.StateCode = stateCode;
                        existing.AddressLine1 = Str(r, "addressLine1", "AddressLine1", "address") ?? existing.AddressLine1;
                        existing.CreditDays = (int)Dec(r, "creditDays", "CreditDays");
                        existing.CreditLimit = Dec(r, "creditLimit", "CreditLimit");
                    }
                    imported++;
                }
                await _db.SaveChangesAsync(ct);
                await _syncService.BumpEntityVersionAsync("customers", ct);
                break;
            }
            case "suppliers":
            {
                var defBranch = await _db.Branches.Select(b => b.Id).FirstOrDefaultAsync(ct);
                for (var i = 0; i < req.Rows.Count; i++)
                {
                    var r = req.Rows[i];
                    var name = Str(r, "name", "Name", "supplierName");
                    if (string.IsNullOrWhiteSpace(name)) { errors.Add(new(i + 2, "Supplier Name is required.")); continue; }
                    var code = Str(r, "code", "Code", "supplierCode");
                    if (string.IsNullOrWhiteSpace(code)) code = $"SUP-{DateTime.UtcNow.Ticks % 100000}-{i}";
                    var stateCode = Str(r, "stateCode", "StateCode");
                    if (string.IsNullOrWhiteSpace(stateCode)) stateCode = "32";

                    var existing = await _db.Suppliers.FirstOrDefaultAsync(x => x.Code.ToLower() == code.ToLower(), ct);
                    if (existing is null)
                    {
                        _db.Suppliers.Add(new Supplier
                        {
                            BranchId = defBranch > 0 ? defBranch : 1,
                            Code = code,
                            Name = name,
                            Phone = Str(r, "phone", "Phone", "mobile"),
                            Email = Str(r, "email", "Email"),
                            Gstin = Str(r, "gstin", "Gstin"),
                            Pan = Str(r, "pan", "Pan"),
                            StateCode = stateCode,
                            City = Str(r, "city", "City"),
                            PinCode = Str(r, "pinCode", "PinCode"),
                            AddressLine1 = Str(r, "addressLine1", "AddressLine1", "address"),
                            BankName = Str(r, "bankName", "BankName"),
                            BankAccountNo = Str(r, "bankAccountNo", "BankAccountNo"),
                            IfscCode = Str(r, "ifscCode", "IfscCode"),
                            OpeningBalance = Dec(r, "openingBalance", "OpeningBalance"),
                            OpeningBalanceType = Str(r, "openingBalanceType", "OpeningBalanceType") is { Length: > 0 } obt ? obt : "Cr",
                            CreditDays = (int)Dec(r, "creditDays", "CreditDays"),
                            CreditLimit = Dec(r, "creditLimit", "CreditLimit"),
                            IsActive = Bool(r, true, "isActive", "IsActive")
                        });
                    }
                    else
                    {
                        existing.Name = name;
                        existing.Phone = Str(r, "phone", "Phone", "mobile") ?? existing.Phone;
                        existing.Gstin = Str(r, "gstin", "Gstin") ?? existing.Gstin;
                        existing.StateCode = stateCode;
                        existing.BankName = Str(r, "bankName", "BankName") ?? existing.BankName;
                        existing.BankAccountNo = Str(r, "bankAccountNo", "BankAccountNo") ?? existing.BankAccountNo;
                        existing.IfscCode = Str(r, "ifscCode", "IfscCode") ?? existing.IfscCode;
                    }
                    imported++;
                }
                await _db.SaveChangesAsync(ct);
                await _syncService.BumpEntityVersionAsync("suppliers", ct);
                break;
            }
            case "accounts":
            {
                var groups = await _db.LedgerGroups.AsNoTracking().ToListAsync(ct);
                var defGroup = groups.FirstOrDefault()?.Id ?? 1;
                for (var i = 0; i < req.Rows.Count; i++)
                {
                    var r = req.Rows[i];
                    var name = Str(r, "name", "Name", "ledgerName");
                    if (string.IsNullOrWhiteSpace(name)) { errors.Add(new(i + 2, "Account / Ledger Name is required.")); continue; }
                    var code = Str(r, "code", "Code");
                    if (string.IsNullOrWhiteSpace(code)) code = $"ACC-{i + 1:D4}";
                    var grpName = Str(r, "group", "Group", "ledgerGroup");
                    var grpId = groups.FirstOrDefault(g => g.Name.Equals(grpName, StringComparison.OrdinalIgnoreCase) || g.Code.Equals(grpName, StringComparison.OrdinalIgnoreCase))?.Id ?? defGroup;

                    var existing = await _db.Ledgers.FirstOrDefaultAsync(x => x.Code.ToLower() == code.ToLower() || x.Name.ToLower() == name.ToLower(), ct);
                    if (existing is null)
                    {
                        _db.Ledgers.Add(new Ledger
                        {
                            LedgerGroupId = grpId,
                            Code = code,
                            Name = name,
                            OpeningBalance = Dec(r, "openingBalance", "OpeningBalance"),
                            OpeningBalanceType = Str(r, "openingBalanceType", "OpeningBalanceType") is { Length: > 0 } obt ? obt : "Dr",
                            Gstin = Str(r, "gstin", "Gstin"),
                            StateCode = Str(r, "stateCode", "StateCode") is { Length: > 0 } sc ? sc : "32",
                            Phone = Str(r, "phone", "Phone"),
                            Email = Str(r, "email", "Email")
                        });
                    }
                    else
                    {
                        existing.Name = name;
                        existing.LedgerGroupId = grpId;
                        existing.OpeningBalance = Dec(r, "openingBalance", "OpeningBalance");
                    }
                    imported++;
                }
                await _db.SaveChangesAsync(ct);
                break;
            }
            case "items":
            {
                var cats = await _db.ItemCategories.ToListAsync(ct);
                var brands = await _db.Brands.ToListAsync(ct);
                var units = await _db.UnitsOfMeasure.ToListAsync(ct);
                var taxes = await _db.TaxMasters.ToListAsync(ct);
                var types = await _db.ItemTypes.ToListAsync(ct);
                var defCat = cats.FirstOrDefault()?.Id ?? 1;
                var defUnit = units.FirstOrDefault()?.Id ?? 1;
                var defBranch = await _db.Branches.Select(b => b.Id).FirstOrDefaultAsync(ct);
                if (defBranch == 0) defBranch = 1;

                var profileKeys = new[] { "modelYear", "registrationNo", "chassisNo", "engineNo", "fuelType", "odometerKm", "ownerSerial", "storageTemp", "scheduleType", "composition", "packingSize", "modelNo", "pluCode", "shelfLifeDays" };

                for (var i = 0; i < req.Rows.Count; i++)
                {
                    var r = req.Rows[i];
                    var code = Str(r, "code", "Code", "sku", "SKU");
                    var name = Str(r, "name", "Name", "itemName");
                    if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
                    { errors.Add(new(i + 2, "Item Code/SKU and Item Name are required.")); continue; }

                    var typeName = Str(r, "itemType", "ItemType", "profileKind");
                    var matchedType = string.IsNullOrWhiteSpace(typeName)
                        ? null
                        : types.FirstOrDefault(t => t.Name.Equals(typeName, StringComparison.OrdinalIgnoreCase) || t.Code.Equals(typeName, StringComparison.OrdinalIgnoreCase) || t.ProfileKind.Equals(typeName, StringComparison.OrdinalIgnoreCase));

                    var attrs = new Dictionary<string, string>();
                    foreach (var pk in profileKeys)
                    {
                        var val = Str(r, pk);
                        if (!string.IsNullOrWhiteSpace(val)) attrs[pk] = val;
                    }
                    var attrsJson = attrs.Count > 0 ? JsonSerializer.Serialize(attrs) : null;

                    var catName = Str(r, "category", "Category");
                    var catId = cats.FirstOrDefault(c => c.Name.Equals(catName, StringComparison.OrdinalIgnoreCase) || c.Code.Equals(catName, StringComparison.OrdinalIgnoreCase))?.Id ?? defCat;

                    var unitName = Str(r, "unit", "Unit", "uom", "UOM");
                    var unitId = units.FirstOrDefault(u => u.Code.Equals(unitName, StringComparison.OrdinalIgnoreCase) || u.Name.Equals(unitName, StringComparison.OrdinalIgnoreCase))?.Id ?? defUnit;

                    var brandName = Str(r, "brand", "Brand");
                    long? brandId = string.IsNullOrWhiteSpace(brandName)
                        ? null
                        : brands.FirstOrDefault(b => b.Name.Equals(brandName, StringComparison.OrdinalIgnoreCase) || b.Code.Equals(brandName, StringComparison.OrdinalIgnoreCase))?.Id;

                    var taxName = Str(r, "taxSlab", "TaxSlab", "tax", "gst");
                    long? taxId = string.IsNullOrWhiteSpace(taxName)
                        ? taxes.FirstOrDefault()?.Id
                        : taxes.FirstOrDefault(t => t.Name.Equals(taxName, StringComparison.OrdinalIgnoreCase))?.Id ?? taxes.FirstOrDefault()?.Id;

                    var barcode = Str(r, "barcode", "Barcode");
                    var isMed = matchedType?.ProfileKind is "Medicine" or "Grocery";
                    var existing = await _db.Items.FirstOrDefaultAsync(x => x.Code.ToLower() == code.ToLower(), ct);
                    if (existing is null)
                    {
                        _db.Items.Add(new Item
                        {
                            BranchId = defBranch,
                            Code = code,
                            Name = name,
                            Barcode = string.IsNullOrWhiteSpace(barcode) ? $"890{DateTime.UtcNow.Ticks % 1000000000:D9}" : barcode,
                            IsAutoBarcode = string.IsNullOrWhiteSpace(barcode),
                            HsnCode = Str(r, "hsnCode", "HsnCode", "hsn"),
                            CategoryId = catId,
                            ItemTypeId = matchedType?.Id,
                            BrandId = brandId,
                            BaseUnitId = unitId,
                            TaxMasterId = taxId,
                            TrackBatch = isMed,
                            TrackExpiry = isMed,
                            PurchaseRate = Dec(r, "purchaseRate", "PurchaseRate"),
                            LandingCost = Dec(r, "landingCost", "LandingCost"),
                            SalesRate = Dec(r, "salesRate", "SalesRate"),
                            WholesaleRate = Dec(r, "wholesaleRate", "WholesaleRate"),
                            SpecialRate = Dec(r, "specialRate", "SpecialRate"),
                            Mrp = Dec(r, "mrp", "Mrp", "MRP"),
                            OpeningStockQty = Dec(r, "openingStockQty", "OpeningStockQty", "openingStock"),
                            ReorderLevel = Dec(r, "reorderLevel", "ReorderLevel"),
                            ProfileAttributesJson = attrsJson,
                            IsActive = Bool(r, true, "isActive", "IsActive")
                        });
                    }
                    else
                    {
                        existing.Name = name;
                        existing.HsnCode = Str(r, "hsnCode", "HsnCode", "hsn") ?? existing.HsnCode;
                        existing.CategoryId = catId;
                        existing.ItemTypeId = matchedType?.Id ?? existing.ItemTypeId;
                        existing.BrandId = brandId ?? existing.BrandId;
                        existing.BaseUnitId = unitId;
                        existing.TaxMasterId = taxId ?? existing.TaxMasterId;
                        existing.PurchaseRate = Dec(r, "purchaseRate", "PurchaseRate");
                        existing.SalesRate = Dec(r, "salesRate", "SalesRate");
                        existing.Mrp = Dec(r, "mrp", "Mrp", "MRP");
                        if (attrsJson is not null) existing.ProfileAttributesJson = attrsJson;
                    }
                    imported++;
                }
                await _db.SaveChangesAsync(ct);
                await _syncService.BumpEntityVersionAsync("items", ct);
                break;
            }
            case "sales":
            {
                var defBranch = await _db.Branches.Select(b => b.Id).FirstOrDefaultAsync(ct);
                if (defBranch == 0) defBranch = 1;
                var defGodown = await _db.Godowns.Select(g => g.Id).FirstOrDefaultAsync(ct);
                if (defGodown == 0) defGodown = 1;
                var defDoc = await _db.DocumentTypes.Where(d => d.TransactionKind == DocumentTransactionKind.Sales).Select(d => d.Id).FirstOrDefaultAsync(ct);
                if (defDoc == 0) defDoc = 1;
                var defFy = await _db.FinancialYears.Where(f => f.IsCurrent).Select(f => f.Id).FirstOrDefaultAsync(ct);
                if (defFy == 0) defFy = 1;

                var customers = await _db.Customers.AsNoTracking().ToListAsync(ct);
                var items = await _db.Items.AsNoTracking().ToListAsync(ct);
                var userId = _tenantContext.UserId ?? 0;

                var grouped = req.Rows
                    .Select((row, idx) => (row, idx))
                    .GroupBy(x => Str(x.row, "invoiceNumber", "InvoiceNumber", "refNo") ?? $"ROW-{x.idx}");

                foreach (var grp in grouped)
                {
                    var first = grp.First().row;
                    var custKey = Str(first, "customer", "Customer", "customerCode", "phone");
                    var cust = customers.FirstOrDefault(c =>
                        c.Code.Equals(custKey, StringComparison.OrdinalIgnoreCase) ||
                        c.Name.Equals(custKey, StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrWhiteSpace(c.Phone) && c.Phone == custKey)) ?? customers.FirstOrDefault();

                    if (cust is null)
                    {
                        errors.Add(new(grp.First().idx + 2, $"Customer '{custKey}' not found."));
                        continue;
                    }

                    var lines = new List<SalesLineInput>();
                    var lineErr = false;
                    foreach (var (r, idx) in grp)
                    {
                        var itemKey = Str(r, "itemCode", "ItemCode", "sku", "barcode", "itemName");
                        var it = items.FirstOrDefault(x =>
                            x.Code.Equals(itemKey, StringComparison.OrdinalIgnoreCase) ||
                            (!string.IsNullOrWhiteSpace(x.Barcode) && x.Barcode.Equals(itemKey, StringComparison.OrdinalIgnoreCase)) ||
                            x.Name.Equals(itemKey, StringComparison.OrdinalIgnoreCase));
                        if (it is null)
                        {
                            errors.Add(new(idx + 2, $"Item '{itemKey}' not found."));
                            lineErr = true;
                            continue;
                        }
                        var qty = Dec(r, "quantity", "Quantity", "qty");
                        if (qty <= 0) qty = 1;
                        var rate = Dec(r, "unitPrice", "UnitPrice", "rate", "salesRate");
                        if (rate <= 0) rate = it.SalesRate;
                        lines.Add(new SalesLineInput(it.Id, defGodown, Str(r, "batchNo", "BatchNo"), qty, 0m, rate, Dec(r, "discountPercent", "DiscountPercent")));
                    }
                    if (lineErr || lines.Count == 0) continue;

                    var invDate = ParseDate(Str(first, "invoiceDate", "InvoiceDate", "date"));
                    var payMode = Str(first, "paymentMode", "PaymentMode") is { Length: > 0 } pm ? pm : "Credit";
                    await _txService.CreateSalesAsync(new CreateSalesRequest(
                        defBranch, defDoc, defFy, null, false, invDate, cust.Id, defGodown, null, payMode, null, 0m, 0m, false,
                        $"Excel Import ({grp.Key})", lines), userId, ct);
                    imported += grp.Count();
                }
                break;
            }
            case "purchases":
            {
                var defBranch = await _db.Branches.Select(b => b.Id).FirstOrDefaultAsync(ct);
                if (defBranch == 0) defBranch = 1;
                var defGodown = await _db.Godowns.Select(g => g.Id).FirstOrDefaultAsync(ct);
                if (defGodown == 0) defGodown = 1;
                var defDoc = await _db.DocumentTypes.Where(d => d.TransactionKind == DocumentTransactionKind.Purchase).Select(d => d.Id).FirstOrDefaultAsync(ct);
                if (defDoc == 0) defDoc = 1;
                var defFy = await _db.FinancialYears.Where(f => f.IsCurrent).Select(f => f.Id).FirstOrDefaultAsync(ct);
                if (defFy == 0) defFy = 1;

                var suppliers = await _db.Suppliers.AsNoTracking().ToListAsync(ct);
                var items = await _db.Items.AsNoTracking().ToListAsync(ct);
                var userId = _tenantContext.UserId ?? 0;

                var grouped = req.Rows
                    .Select((row, idx) => (row, idx))
                    .GroupBy(x => Str(x.row, "supplierInvoiceNo", "SupplierInvoiceNo", "billNumber", "BillNumber") ?? $"ROW-{x.idx}");

                foreach (var grp in grouped)
                {
                    var first = grp.First().row;
                    var supKey = Str(first, "supplier", "Supplier", "supplierCode");
                    var sup = suppliers.FirstOrDefault(s =>
                        s.Code.Equals(supKey, StringComparison.OrdinalIgnoreCase) ||
                        s.Name.Equals(supKey, StringComparison.OrdinalIgnoreCase)) ?? suppliers.FirstOrDefault();

                    if (sup is null)
                    {
                        errors.Add(new(grp.First().idx + 2, $"Supplier '{supKey}' not found."));
                        continue;
                    }

                    var lines = new List<PurchaseLineInput>();
                    var lineErr = false;
                    foreach (var (r, idx) in grp)
                    {
                        var itemKey = Str(r, "itemCode", "ItemCode", "sku", "barcode", "itemName");
                        var it = items.FirstOrDefault(x =>
                            x.Code.Equals(itemKey, StringComparison.OrdinalIgnoreCase) ||
                            (!string.IsNullOrWhiteSpace(x.Barcode) && x.Barcode.Equals(itemKey, StringComparison.OrdinalIgnoreCase)) ||
                            x.Name.Equals(itemKey, StringComparison.OrdinalIgnoreCase));
                        if (it is null)
                        {
                            errors.Add(new(idx + 2, $"Item '{itemKey}' not found."));
                            lineErr = true;
                            continue;
                        }
                        var qty = Dec(r, "quantity", "Quantity", "qty");
                        if (qty <= 0) qty = 1;
                        var pRate = Dec(r, "purchaseRate", "PurchaseRate", "rate");
                        if (pRate <= 0) pRate = it.PurchaseRate;
                        var mrp = Dec(r, "mrp", "Mrp", "MRP");
                        if (mrp <= 0) mrp = it.Mrp;
                        var sRate = Dec(r, "salesRate", "SalesRate");
                        if (sRate <= 0) sRate = it.SalesRate;
                        DateOnly? exp = DateOnly.TryParse(Str(r, "expiryDate", "ExpiryDate"), out var ed) ? ed : null;
                        lines.Add(new PurchaseLineInput(it.Id, defGodown, Str(r, "batchNo", "BatchNo"), exp, qty, 0m, pRate, mrp, sRate, Dec(r, "discountPercent", "DiscountPercent")));
                    }
                    if (lineErr || lines.Count == 0) continue;

                    var billDate = ParseDate(Str(first, "billDate", "BillDate", "date"));
                    var payMode = Str(first, "paymentMode", "PaymentMode") is { Length: > 0 } pm ? pm : "Credit";
                    await _txService.CreatePurchaseAsync(new CreatePurchaseRequest(
                        defBranch, defDoc, defFy, false, billDate, grp.Key, sup.Id, defGodown, payMode, 0m, 0m, "Excel Import", lines), userId, ct);
                    imported += grp.Count();
                }
                break;
            }
            case "vouchers":
            {
                var defBranch = await _db.Branches.Select(b => b.Id).FirstOrDefaultAsync(ct);
                if (defBranch == 0) defBranch = 1;
                var defDoc = await _db.DocumentTypes.Select(d => d.Id).FirstOrDefaultAsync(ct);
                if (defDoc == 0) defDoc = 1;
                var defFy = await _db.FinancialYears.Where(f => f.IsCurrent).Select(f => f.Id).FirstOrDefaultAsync(ct);
                if (defFy == 0) defFy = 1;

                var ledgers = await _db.Ledgers.AsNoTracking().ToListAsync(ct);
                var userId = _tenantContext.UserId ?? 0;

                for (var i = 0; i < req.Rows.Count; i++)
                {
                    var r = req.Rows[i];
                    var vTypeStr = Str(r, "voucherType", "VoucherType") ?? "Receipt";
                    if (!Enum.TryParse<VoucherType>(vTypeStr, true, out var vType)) vType = VoucherType.Receipt;

                    var drKey = Str(r, "debitLedger", "DebitLedger", "cashOrBankLedger");
                    var crKey = Str(r, "creditLedger", "CreditLedger", "partyLedger");
                    var dr = ledgers.FirstOrDefault(l => l.Name.Equals(drKey, StringComparison.OrdinalIgnoreCase) || l.Code.Equals(drKey, StringComparison.OrdinalIgnoreCase));
                    var cr = ledgers.FirstOrDefault(l => l.Name.Equals(crKey, StringComparison.OrdinalIgnoreCase) || l.Code.Equals(crKey, StringComparison.OrdinalIgnoreCase));
                    var amt = Dec(r, "amount", "Amount");

                    if (dr is null || cr is null || amt <= 0)
                    {
                        errors.Add(new(i + 2, "Valid Debit Ledger, Credit Ledger, and positive Amount are required."));
                        continue;
                    }

                    var vDate = ParseDate(Str(r, "voucherDate", "VoucherDate", "date"));
                    await _txService.CreateVoucherAsync(new CreateVoucherRequest(
                        defBranch, defDoc, defFy, vType, vDate, Str(r, "referenceNumber", "ReferenceNumber"),
                        null, null, Str(r, "narration", "Narration") ?? "Excel Import",
                        [
                            new VoucherLineInput(dr.Id, null, amt, 0m, Str(r, "narration", "Narration")),
                            new VoucherLineInput(cr.Id, null, 0m, amt, Str(r, "narration", "Narration"))
                        ], null), userId, ct);
                    imported++;
                }
                break;
            }
            default:
                throw new InvalidOperationException($"Unsupported import kind '{kind}'.");
        }

        return Ok(ApiResponse<DataImportResult>.Ok(new DataImportResult(req.Rows.Count, imported, errors.Count, errors), $"Imported {imported} of {req.Rows.Count} rows."));
    }

    [HttpGet("seed-files")]
    public ActionResult<ApiResponse<object>> ListSeedFiles([FromServices] IWebHostEnvironment env)
    {
        var dir = Path.Combine(env.ContentRootPath, "SeedData");
        if (!Directory.Exists(dir)) return Ok(ApiResponse<object>.Ok(Array.Empty<string>()));
        var files = Directory.GetFiles(dir, "*.xlsx").Select(Path.GetFileName).OrderBy(x => x).ToList();
        return Ok(ApiResponse<object>.Ok(files));
    }

    [HttpGet("seed-files/{fileName}")]
    public IActionResult DownloadSeedFile(string fileName, [FromServices] IWebHostEnvironment env)
    {
        var safeName = Path.GetFileName(fileName);
        var path = Path.Combine(env.ContentRootPath, "SeedData", safeName);
        if (!System.IO.File.Exists(path)) return NotFound();
        return PhysicalFile(path, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", safeName);
    }

    private static string? Str(Dictionary<string, JsonElement> row, params string[] keys)
    {
        foreach (var k in keys)
        {
            var match = row.FirstOrDefault(p => p.Key.Equals(k, StringComparison.OrdinalIgnoreCase));
            if (match.Key is null) continue;
            var el = match.Value;
            if (el.ValueKind == JsonValueKind.Null || el.ValueKind == JsonValueKind.Undefined) continue;
            var s = el.ValueKind == JsonValueKind.String ? el.GetString() : el.ToString();
            if (!string.IsNullOrWhiteSpace(s)) return s.Trim();
        }
        return null;
    }

    private static decimal Dec(Dictionary<string, JsonElement> row, params string[] keys)
    {
        var s = Str(row, keys);
        return decimal.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : 0m;
    }

    private static bool Bool(Dictionary<string, JsonElement> row, bool fallback, params string[] keys)
    {
        var s = Str(row, keys);
        if (string.IsNullOrWhiteSpace(s)) return fallback;
        return s.Equals("true", StringComparison.OrdinalIgnoreCase) || s == "1" || s.Equals("yes", StringComparison.OrdinalIgnoreCase);
    }

    private static DateOnly ParseDate(string? s)
    {
        if (DateOnly.TryParse(s, out var d)) return d;
        return DateOnly.FromDateTime(DateTime.Today);
    }
}
