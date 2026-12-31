using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Models;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Tenant;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Api.Controllers;

[ApiController]
[Route("api/transactions")]
[Authorize]
public sealed class TransactionsController : ControllerBase
{
    private readonly TenantDbContext _db;
    private readonly ITransactionService _txService;
    private readonly IPdfPurchaseParserService _pdfPurchaseParser;
    private readonly ISettingsService _settingsService;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;

    public TransactionsController(
        TenantDbContext db,
        ITransactionService txService,
        IPdfPurchaseParserService pdfPurchaseParser,
        ISettingsService settingsService,
        ITenantContext tenantContext,
        IClock clock)
    {
        _db = db;
        _txService = txService;
        _pdfPurchaseParser = pdfPurchaseParser;
        _settingsService = settingsService;
        _tenantContext = tenantContext;
        _clock = clock;
    }

    [HttpGet("sales-orders")]
    public async Task<ActionResult<ApiResponse<PagedResult<SalesOrder>>>> GetSalesOrders([FromQuery] PagedRequest req, CancellationToken ct)
    {
        var q = _db.SalesOrders.AsNoTracking().Include(x => x.Lines).AsQueryable();
        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(x => x.Id).Skip((req.ClampedPage - 1) * req.ClampedPageSize).Take(req.ClampedPageSize).ToListAsync(ct);
        return Ok(ApiResponse<PagedResult<SalesOrder>>.Ok(new PagedResult<SalesOrder> { Items = items, Page = req.ClampedPage, PageSize = req.ClampedPageSize, TotalCount = total }));
    }

    [HttpPost("sales-orders")]
    public async Task<ActionResult<ApiResponse<SalesOrder>>> CreateSalesOrder([FromBody] CreateSalesOrderRequest request, CancellationToken ct)
    {
        var order = await _txService.CreateSalesOrderAsync(request, _tenantContext.UserId ?? 0, ct);
        return Ok(ApiResponse<SalesOrder>.Ok(order, "Sales order saved."));
    }

    [HttpPost("sales-orders/{id:long}/convert")]
    public async Task<ActionResult<ApiResponse<SalesInvoice>>> ConvertSalesOrderToInvoice(
        long id,
        [FromQuery] long documentTypeId = 1,
        [FromQuery] long financialYearId = 1,
        [FromQuery] string paymentMode = "Credit",
        CancellationToken ct = default)
    {
        var ord = await _db.SalesOrders.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new InvalidOperationException($"Sales order #{id} not found.");
        if (ord.Status == "Converted")
            throw new InvalidOperationException($"Sales order '{ord.OrderNumber}' is already converted.");

        var inv = await _txService.CreateSalesAsync(new CreateSalesRequest(
            ord.BranchId,
            documentTypeId,
            financialYearId,
            ord.Id,
            false,
            DateOnly.FromDateTime(_clock.UtcNow),
            ord.CustomerId,
            ord.GodownId,
            ord.TransporterId,
            string.IsNullOrWhiteSpace(ord.PaymentMode) ? paymentMode : ord.PaymentMode,
            ord.CostCentreId,
            ord.OtherCharges,
            ord.RoundOff,
            false,
            ord.Notes ?? $"Converted from Sales Order {ord.OrderNumber}",
            ord.Lines.Select(l => new SalesLineInput(l.ItemId, ord.GodownId, null, l.Quantity, 0m, l.UnitPrice, l.DiscountPercent)).ToList(),
            BillingName: ord.BillingName,
            CustomerPhone: ord.CustomerPhone,
            BillingAddress: ord.BillingAddress,
            SupplyType: ord.SupplyType,
            TaxMode: ord.TaxMode,
            PriceTier: ord.PriceTier,
            AgentId: ord.AgentId,
            SalesmanId: ord.SalesmanId,
            AreaId: ord.AreaId,
            RouteId: ord.RouteId,
            ReferenceNumber: ord.ReferenceNumber,
            VehicleNumber: ord.VehicleNumber,
            TransportMode: ord.TransportMode,
            CoolieAmount: ord.CoolieAmount,
            FreightAmount: ord.FreightAmount,
            ShippingName: ord.ShippingName,
            ShippingAddress: ord.ShippingAddress,
            ShippingGstin: ord.ShippingGstin,
            ShippingStateCode: ord.ShippingStateCode,
            PaymentTerms: ord.PaymentTerms), _tenantContext.UserId ?? 0, ct);

        ord.Status = "Converted";
        foreach (var l in ord.Lines) l.FulfilledQuantity = l.Quantity;
        await _db.SaveChangesAsync(ct);

        return Ok(ApiResponse<SalesInvoice>.Ok(inv, $"Sales Order {ord.OrderNumber} converted to Invoice {inv.InvoiceNumber}."));
    }

    [HttpGet("sales")]
    public async Task<ActionResult<ApiResponse<PagedResult<SalesInvoiceListItemDto>>>> GetSales(
        [FromQuery] PagedRequest req,
        [FromQuery] long? branchId,
        [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate,
        [FromQuery] string? search,
        CancellationToken ct)
    {
        var q = _db.SalesInvoices.AsNoTracking().AsQueryable();
        if (branchId.HasValue) q = q.Where(x => x.BranchId == branchId.Value);
        if (fromDate.HasValue) q = q.Where(x => x.InvoiceDate >= fromDate.Value);
        if (toDate.HasValue) q = q.Where(x => x.InvoiceDate <= toDate.Value);

        var branches = await _db.Branches.AsNoTracking().ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        var customers = await _db.Customers.AsNoTracking().ToDictionaryAsync(c => c.Id, ct);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var matchingCustomerIds = customers.Values
                .Where(c => c.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || (c.Phone?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false))
                .Select(c => c.Id)
                .ToHashSet();

            q = q.Where(x => x.InvoiceNumber.Contains(term) || matchingCustomerIds.Contains(x.CustomerId));
        }

        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(x => x.Id)
            .Skip((req.ClampedPage - 1) * req.ClampedPageSize)
            .Take(req.ClampedPageSize)
            .ToListAsync(ct);

        var items = rows.Select(s =>
        {
            customers.TryGetValue(s.CustomerId, out var cust);
            branches.TryGetValue(s.BranchId, out var bName);
            return new SalesInvoiceListItemDto(
                s.Id,
                s.BranchId,
                bName ?? $"Branch #{s.BranchId}",
                s.IsReturn,
                s.InvoiceNumber,
                s.InvoiceDate,
                s.CustomerId,
                cust?.Name ?? $"Customer #{s.CustomerId}",
                cust?.WhatsAppNumber ?? cust?.Phone,
                s.PaymentMode,
                s.TaxableTotal,
                s.CgstTotal + s.SgstTotal + s.IgstTotal,
                s.CessTotal + s.CigaretteCessTotal,
                s.RoundOff,
                s.GrandTotal,
                s.IsPosted,
                s.ApprovalStatus);
        }).ToList();

        return Ok(ApiResponse<PagedResult<SalesInvoiceListItemDto>>.Ok(new PagedResult<SalesInvoiceListItemDto>
        {
            Items = items,
            Page = req.ClampedPage,
            PageSize = req.ClampedPageSize,
            TotalCount = total
        }));
    }

    [HttpGet("sales/{id:long}")]
    public async Task<ActionResult<ApiResponse<SalesInvoiceDetailDto>>> GetSalesById(long id, CancellationToken ct)
    {
        var inv = await _db.SalesInvoices
            .AsNoTracking()
            .Include(x => x.Lines)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        if (inv is null)
            return NotFound(ApiResponse<SalesInvoiceDetailDto>.Fail("Sales invoice not found.", ErrorCodes.NotFound));

        var company = await _db.Companies.AsNoTracking().FirstOrDefaultAsync(ct);
        var branch = await _db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == inv.BranchId, ct);
        var cust = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == inv.CustomerId, ct);
        var godown = await _db.Godowns.AsNoTracking().FirstOrDefaultAsync(g => g.Id == inv.GodownId, ct);
        var docType = await _db.DocumentTypes.AsNoTracking().FirstOrDefaultAsync(d => d.Id == inv.DocumentTypeId, ct);
        var itemIds = inv.Lines.Select(l => l.ItemId).Distinct().ToList();
        var items = await _db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);

        var lineDtos = inv.Lines.Select(l =>
        {
            items.TryGetValue(l.ItemId, out var it);
            return new SalesInvoiceLineDetailDto(
                l.Id,
                l.ItemId,
                it?.Code ?? l.ItemId.ToString(),
                it?.Name ?? $"Item #{l.ItemId}",
                it?.HsnCode,
                l.GodownId,
                l.BatchNo,
                l.Quantity,
                l.FreeQuantity,
                l.UnitPrice,
                l.DiscountPercent,
                l.DiscountAmount,
                l.TaxableValue,
                l.GstPercent,
                l.CgstAmount,
                l.SgstAmount,
                l.IgstAmount,
                l.AdditionalCessAmount,
                l.CigaretteCessAmount,
                l.LineTotal);
        }).ToList();

        var resolvedSettings = await _settingsService.GetResolvedSettingsAsync(new SettingScopeContext(inv.BranchId), ct);
        string? GetSettingText(string key) =>
            resolvedSettings.Settings.FirstOrDefault(s => s.Key == key)?.Value?.ToString() is { Length: > 0 } str ? str : null;

        var dto = new SalesInvoiceDetailDto(
            inv.Id,
            inv.BranchId,
            branch?.Name ?? $"Branch #{inv.BranchId}",
            branch?.StateCode ?? "32",
            branch?.Gstin ?? company?.Gstin,
            company?.Name ?? "OFA Enterprise",
            company?.CurrencySymbol ?? "₹",
            GetSettingText("company.termsAndConditions"),
            GetSettingText("company.declaration"),
            GetSettingText("company.bankName"),
            GetSettingText("company.bankAccountNo"),
            GetSettingText("company.bankIfscCode"),
            inv.DocumentTypeId,
            docType?.Name ?? "Tax Invoice",
            inv.IsReturn,
            inv.InvoiceNumber,
            inv.InvoiceDate,
            inv.CustomerId,
            cust?.Name ?? $"Customer #{inv.CustomerId}",
            cust?.StateCode ?? "32",
            cust?.Gstin,
            cust?.Phone ?? cust?.WhatsAppNumber,
            cust?.AddressLine1,
            inv.GodownId,
            godown?.Name ?? $"Godown #{inv.GodownId}",
            inv.PaymentMode,
            inv.TaxableTotal,
            inv.CgstTotal,
            inv.SgstTotal,
            inv.IgstTotal,
            inv.CessTotal,
            inv.CigaretteCessTotal,
            inv.OtherCharges,
            inv.RoundOff,
            inv.GrandTotal,
            inv.IsPosted,
            inv.ApprovalStatus,
            inv.Narration,
            lineDtos,
            docType?.PrintFormatCode);

        return Ok(ApiResponse<SalesInvoiceDetailDto>.Ok(dto));
    }

    [HttpPost("sales")]
    public async Task<ActionResult<ApiResponse<SalesInvoice>>> CreateSales([FromBody] CreateSalesRequest request, CancellationToken ct)
    {
        var invoice = await _txService.CreateSalesAsync(request, _tenantContext.UserId ?? 0, ct);
        return Ok(ApiResponse<SalesInvoice>.Ok(invoice, "Sales invoice saved."));
    }

    [HttpGet("purchases")]
    public async Task<ActionResult<ApiResponse<PagedResult<PurchaseInvoiceListItemDto>>>> GetPurchases(
        [FromQuery] PagedRequest req,
        [FromQuery] long? branchId,
        [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate,
        CancellationToken ct)
    {
        var q = _db.PurchaseInvoices.AsNoTracking().AsQueryable();
        if (branchId.HasValue) q = q.Where(x => x.BranchId == branchId.Value);
        if (fromDate.HasValue) q = q.Where(x => x.BillDate >= fromDate.Value);
        if (toDate.HasValue) q = q.Where(x => x.BillDate <= toDate.Value);

        var suppliers = await _db.Suppliers.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(x => x.Id)
            .Skip((req.ClampedPage - 1) * req.ClampedPageSize)
            .Take(req.ClampedPageSize)
            .ToListAsync(ct);

        var items = rows.Select(p => new PurchaseInvoiceListItemDto(
            p.Id,
            p.BranchId,
            p.IsReturn,
            p.BillNumber,
            p.SupplierInvoiceNo,
            p.BillDate,
            p.SupplierId,
            suppliers.TryGetValue(p.SupplierId, out var sName) ? sName : $"Supplier #{p.SupplierId}",
            p.PaymentMode,
            p.TaxableTotal,
            p.CgstTotal + p.SgstTotal + p.IgstTotal + p.CessTotal + p.CigaretteCessTotal,
            p.GrandTotal,
            p.IsPosted,
            p.ApprovalStatus)).ToList();

        return Ok(ApiResponse<PagedResult<PurchaseInvoiceListItemDto>>.Ok(new PagedResult<PurchaseInvoiceListItemDto>
        {
            Items = items,
            Page = req.ClampedPage,
            PageSize = req.ClampedPageSize,
            TotalCount = total
        }));
    }

    [HttpGet("purchases/{id:long}")]
    public async Task<ActionResult<ApiResponse<PurchaseInvoiceDetailDto>>> GetPurchaseById(long id, CancellationToken ct)
    {
        var bill = await _db.PurchaseInvoices
            .AsNoTracking()
            .Include(x => x.Lines)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        if (bill is null)
            return NotFound(ApiResponse<PurchaseInvoiceDetailDto>.Fail("Purchase bill not found.", ErrorCodes.NotFound));

        var company = await _db.Companies.AsNoTracking().FirstOrDefaultAsync(ct);
        var branch = await _db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == bill.BranchId, ct);
        var sup = await _db.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == bill.SupplierId, ct);
        var godown = await _db.Godowns.AsNoTracking().FirstOrDefaultAsync(g => g.Id == bill.GodownId, ct);
        var docType = await _db.DocumentTypes.AsNoTracking().FirstOrDefaultAsync(d => d.Id == bill.DocumentTypeId, ct);
        var itemIds = bill.Lines.Select(l => l.ItemId).Distinct().ToList();
        var items = await _db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);

        var lineDtos = bill.Lines.Select(l =>
        {
            items.TryGetValue(l.ItemId, out var it);
            return new PurchaseInvoiceLineDetailDto(
                l.Id,
                l.ItemId,
                it?.Code ?? l.ItemId.ToString(),
                it?.Name ?? $"Item #{l.ItemId}",
                it?.HsnCode,
                l.GodownId,
                l.BatchNo,
                l.ExpiryDate,
                l.Quantity,
                l.FreeQuantity,
                l.PurchaseRate,
                l.DiscountPercent,
                l.DiscountAmount,
                (l.Quantity + l.FreeQuantity) > 0 ? Math.Round(l.LineTotal / (l.Quantity + l.FreeQuantity), 4) : l.PurchaseRate,
                l.Mrp,
                l.SalesRate,
                l.TaxableValue,
                l.GstPercent,
                l.CgstAmount,
                l.SgstAmount,
                l.IgstAmount,
                l.AdditionalCessAmount,
                l.CigaretteCessAmount,
                l.LineTotal);
        }).ToList();

        var resolvedSettings = await _settingsService.GetResolvedSettingsAsync(new SettingScopeContext(bill.BranchId), ct);
        string? GetSettingText(string key) =>
            resolvedSettings.Settings.FirstOrDefault(s => s.Key == key)?.Value?.ToString() is { Length: > 0 } str ? str : null;

        var dto = new PurchaseInvoiceDetailDto(
            bill.Id,
            bill.BranchId,
            branch?.Name ?? $"Branch #{bill.BranchId}",
            branch?.StateCode ?? "32",
            branch?.Gstin ?? company?.Gstin,
            company?.Name ?? "OFA Enterprise",
            company?.CurrencySymbol ?? "₹",
            GetSettingText("company.termsAndConditions"),
            GetSettingText("company.declaration"),
            bill.DocumentTypeId,
            docType?.Name ?? (bill.IsReturn ? "Purchase Return" : "Purchase Invoice"),
            docType?.PrintFormatCode,
            bill.IsReturn,
            bill.BillNumber,
            bill.SupplierInvoiceNo,
            bill.BillDate,
            bill.SupplierId,
            sup?.Name ?? $"Supplier #{bill.SupplierId}",
            sup?.StateCode ?? "32",
            sup?.Gstin,
            sup?.Phone,
            sup?.AddressLine1,
            bill.GodownId,
            godown?.Name ?? $"Godown #{bill.GodownId}",
            bill.PaymentMode,
            bill.TaxableTotal,
            bill.CgstTotal,
            bill.SgstTotal,
            bill.IgstTotal,
            bill.CessTotal,
            bill.CigaretteCessTotal,
            bill.OtherCharges,
            bill.RoundOff,
            bill.GrandTotal,
            bill.IsPosted,
            bill.ApprovalStatus,
            bill.Narration,
            lineDtos);

        return Ok(ApiResponse<PurchaseInvoiceDetailDto>.Ok(dto));
    }

    [HttpPost("purchases/parse-pdf")]
    [RequestSizeLimit(15 * 1024 * 1024)]
    public async Task<ActionResult<ApiResponse<ParsedPurchasePdfResponse>>> ParsePurchasePdf(IFormFile file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            throw new InvalidOperationException("Please attach a non-empty PDF invoice file.");

        if (!file.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(file.ContentType, "application/pdf", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Only .pdf invoice files are supported.");
        }

        await using var stream = file.OpenReadStream();
        var parsed = await _pdfPurchaseParser.ParsePurchasePdfAsync(stream, file.FileName, ct);
        return Ok(ApiResponse<ParsedPurchasePdfResponse>.Ok(parsed, "Purchase PDF parsed."));
    }

    [HttpPost("purchases")]
    public async Task<ActionResult<ApiResponse<PurchaseInvoice>>> CreatePurchase([FromBody] CreatePurchaseRequest request, CancellationToken ct)
    {
        var bill = await _txService.CreatePurchaseAsync(request, _tenantContext.UserId ?? 0, ct);
        return Ok(ApiResponse<PurchaseInvoice>.Ok(bill, "Purchase bill saved."));
    }

    [HttpGet("vouchers")]
    public async Task<ActionResult<ApiResponse<PagedResult<Voucher>>>> GetVouchers([FromQuery] PagedRequest req, CancellationToken ct)
    {
        var q = _db.Vouchers.AsNoTracking().AsQueryable();
        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(x => x.Id).Skip((req.ClampedPage - 1) * req.ClampedPageSize).Take(req.ClampedPageSize).ToListAsync(ct);
        return Ok(ApiResponse<PagedResult<Voucher>>.Ok(new PagedResult<Voucher> { Items = items, Page = req.ClampedPage, PageSize = req.ClampedPageSize, TotalCount = total }));
    }

    [HttpPost("vouchers")]
    public async Task<ActionResult<ApiResponse<Voucher>>> CreateVoucher([FromBody] CreateVoucherRequest request, CancellationToken ct)
    {
        var voucher = await _txService.CreateVoucherAsync(request, _tenantContext.UserId ?? 0, ct);
        return Ok(ApiResponse<Voucher>.Ok(voucher, "Voucher saved."));
    }

    [HttpGet("ageing")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<BillAgeingSummaryDto>>>> GetAgeing(
        [FromQuery] long? partyLedgerId,
        [FromQuery] string? ageingType,
        [FromQuery] bool pendingOnly = true,
        CancellationToken ct = default)
    {
        var query = _db.BillAgeings.AsNoTracking().AsQueryable();
        if (partyLedgerId.HasValue) query = query.Where(a => a.PartyLedgerId == partyLedgerId.Value);
        if (!string.IsNullOrWhiteSpace(ageingType)) query = query.Where(a => a.AgeingType == ageingType);
        if (pendingOnly) query = query.Where(a => !a.IsFullySettled);

        var ledgers = await _db.Ledgers.AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.Name, ct);
        var today = DateOnly.FromDateTime(_clock.UtcNow);
        var list = await query.OrderBy(a => a.DueDate).ToListAsync(ct);

        var result = list.Select(a => new BillAgeingSummaryDto(
            a.Id,
            a.BranchId,
            a.PartyLedgerId,
            ledgers.TryGetValue(a.PartyLedgerId, out var name) ? name : $"Ledger #{a.PartyLedgerId}",
            a.AgeingType,
            a.BillNumber,
            a.BillDate,
            a.DueDate,
            a.BillAmount,
            a.SettledAmount,
            a.PendingAmount,
            Math.Max(0, today.DayNumber - a.DueDate.DayNumber))).ToList();

        return Ok(ApiResponse<IReadOnlyList<BillAgeingSummaryDto>>.Ok(result));
    }

    [HttpGet("stock-balances")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ItemStockBalance>>>> GetStockBalances([FromQuery] long? branchId, CancellationToken ct)
    {
        var q = _db.ItemStockBalances.AsNoTracking().AsQueryable();
        if (branchId.HasValue) q = q.Where(s => s.BranchId == branchId.Value);
        return Ok(ApiResponse<IReadOnlyList<ItemStockBalance>>.Ok(await q.ToListAsync(ct)));
    }

    [HttpGet("ledger-balances")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<LedgerBalance>>>> GetLedgerBalances([FromQuery] long? branchId, CancellationToken ct)
    {
        var q = _db.LedgerBalances.AsNoTracking().AsQueryable();
        if (branchId.HasValue) q = q.Where(l => l.BranchId == branchId.Value);
        return Ok(ApiResponse<IReadOnlyList<LedgerBalance>>.Ok(await q.ToListAsync(ct)));
    }
}
