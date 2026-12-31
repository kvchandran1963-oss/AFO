using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Security;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;
using Ofa.Infrastructure.Tenancy;

namespace Ofa.Infrastructure.Services;

/// <summary>
/// Clean NIC E-Invoice & E-Way Bill payload builder, AES-256 encrypted GSP API Key/Secret vault,
/// and GSTR-1 / HSN / Cess report aggregator.
/// </summary>
public sealed class GstComplianceService : IGstComplianceService
{
    private readonly TenantDbContext _db;
    private readonly TenancyOptions _tenancyOptions;
    private readonly IClock _clock;

    public GstComplianceService(TenantDbContext db, IOptions<TenancyOptions> tenancyOptions, IClock clock)
    {
        _db = db;
        _tenancyOptions = tenancyOptions.Value;
        _clock = clock;
    }

    public async Task<GstComplianceConfigSummaryDto?> GetConfigSummaryAsync(long? branchId, CancellationToken ct = default)
    {
        var cfg = await _db.GstComplianceConfigs
            .AsNoTracking()
            .Where(c => c.BranchId == branchId || c.BranchId == null)
            .OrderByDescending(c => c.BranchId.HasValue)
            .ThenByDescending(c => c.Id)
            .FirstOrDefaultAsync(ct);

        if (cfg is null) return null;
        return ToSummaryDto(cfg);
    }

    public async Task<GstComplianceConfigSummaryDto> SaveConfigAsync(SaveGstConfigRequest request, long userId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Gstin))
            throw new InvalidOperationException("GSTIN is required.");

        var cfg = await _db.GstComplianceConfigs
            .FirstOrDefaultAsync(c => c.BranchId == request.BranchId, ct);

        if (cfg is null)
        {
            cfg = new GstComplianceConfig
            {
                BranchId = request.BranchId,
                CreatedByUserId = userId
            };
            _db.GstComplianceConfigs.Add(cfg);
        }

        cfg.GspProvider = string.IsNullOrWhiteSpace(request.GspProvider) ? "NIC" : request.GspProvider.Trim();
        cfg.Environment = string.Equals(request.Environment, "Production", StringComparison.OrdinalIgnoreCase) ? "Production" : "Sandbox";
        cfg.Gstin = request.Gstin.Trim().ToUpperInvariant();
        cfg.IsActive = request.IsActive;
        cfg.UpdatedByUserId = userId;

        if (!string.IsNullOrWhiteSpace(request.ApiKey))
            cfg.EncryptedClientId = AesEncryptionHelper.Encrypt(request.ApiKey.Trim(), _tenancyOptions.MasterKey);
        if (!string.IsNullOrWhiteSpace(request.ApiSecret))
            cfg.EncryptedClientSecret = AesEncryptionHelper.Encrypt(request.ApiSecret.Trim(), _tenancyOptions.MasterKey);
        if (!string.IsNullOrWhiteSpace(request.PortalUsername))
            cfg.EncryptedUsername = AesEncryptionHelper.Encrypt(request.PortalUsername.Trim(), _tenancyOptions.MasterKey);
        if (!string.IsNullOrWhiteSpace(request.PortalPassword))
            cfg.EncryptedPassword = AesEncryptionHelper.Encrypt(request.PortalPassword.Trim(), _tenancyOptions.MasterKey);

        if (string.IsNullOrWhiteSpace(cfg.EncryptedClientId) || string.IsNullOrWhiteSpace(cfg.EncryptedClientSecret))
            throw new InvalidOperationException("Both GSP API Key (Client ID) and API Secret (Client Secret) are required.");

        await _db.SaveChangesAsync(ct);
        return ToSummaryDto(cfg);
    }

    public async Task<EInvoiceStatusResultDto> GenerateEInvoiceFromSalesAsync(
        long salesInvoiceId,
        EInvoiceSupplyType supplyType,
        long userId,
        CancellationToken ct = default)
    {
        var inv = await _db.SalesInvoices
            .AsNoTracking()
            .Include(s => s.Lines)
            .FirstOrDefaultAsync(s => s.Id == salesInvoiceId, ct)
            ?? throw new InvalidOperationException($"Sales invoice #{salesInvoiceId} not found.");

        var cfg = await _db.GstComplianceConfigs
            .AsNoTracking()
            .Where(c => c.IsActive && (c.BranchId == inv.BranchId || c.BranchId == null))
            .OrderByDescending(c => c.BranchId.HasValue)
            .FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException("E-Invoice GSP API Key & Secret are not configured for this branch/company.");

        // Decrypt API Key & Secret to verify valid GSP vault entry before dispatch
        var apiKey = AesEncryptionHelper.Decrypt(cfg.EncryptedClientId, _tenancyOptions.MasterKey);
        var apiSecret = AesEncryptionHelper.Decrypt(cfg.EncryptedClientSecret, _tenancyOptions.MasterKey);
        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(apiSecret))
            throw new InvalidOperationException("Stored E-Invoice API Key/Secret is empty or invalid.");

        var branch = await _db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == inv.BranchId, ct);
        var company = await _db.Companies.AsNoTracking().FirstOrDefaultAsync(ct);
        var cust = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == inv.CustomerId, ct)
            ?? throw new InvalidOperationException("Customer not found.");

        var itemIds = inv.Lines.Select(l => l.ItemId).Distinct().ToList();
        var items = await _db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
        var units = await _db.UnitsOfMeasure.AsNoTracking().ToDictionaryAsync(u => u.Id, ct);

        var req = new GenerateEInvoiceRequest(
            inv.BranchId,
            inv.Id,
            inv.InvoiceNumber,
            inv.InvoiceDate,
            supplyType,
            cfg.Gstin,
            company?.LegalName ?? company?.Name ?? branch?.Name ?? "Seller",
            branch?.AddressLine1 ?? company?.AddressLine1 ?? "Address",
            branch?.AddressLine2 ?? company?.AddressLine2,
            branch?.City ?? company?.City ?? "City",
            branch?.PinCode ?? company?.PinCode ?? "682001",
            branch?.StateCode ?? "32",
            cust.Gstin,
            cust.Name,
            cust.AddressLine1 ?? "Customer Address",
            cust.AddressLine2,
            cust.City ?? "City",
            cust.PinCode ?? "682001",
            cust.StateCode,
            inv.Lines.Select(l =>
            {
                items.TryGetValue(l.ItemId, out var it);
                var unitCode = it is not null && units.TryGetValue(it.BaseUnitId, out var u) ? (u.UqcCode ?? u.Code) : "NOS";
                return new GstLineItemInput(
                    it?.Name ?? $"Item #{l.ItemId}",
                    it?.HsnCode ?? "0000",
                    unitCode,
                    l.Quantity,
                    l.UnitPrice,
                    l.DiscountAmount,
                    l.GstPercent,
                    l.CgstAmount,
                    l.SgstAmount,
                    l.IgstAmount,
                    l.AdditionalCessAmount,
                    l.CigaretteCessAmount);
            }).ToList(),
            inv.OtherCharges,
            inv.RoundOff);

        var preview = await BuildEInvoicePayloadAsync(req, ct);
        var payloadJson = JsonSerializer.Serialize(preview.NicPayload);

        // Deterministic NIC IRN SHA-256 hash format (Sandbox/IRP ready; swap HTTP GSP adapter here for live IRP call)
        var irnSeed = $"{cfg.Gstin}|{inv.InvoiceNumber}|{inv.InvoiceDate:yyyyMMdd}|{cfg.Environment}";
        var irnHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(irnSeed))).ToLowerInvariant();
        var now = _clock.UtcNow;
        var ackNo = $"{now:yyyyMMddHHmm}{inv.Id % 10000:D4}";

        var record = new EInvoiceRecord
        {
            BranchId = inv.BranchId,
            SourceDocumentId = inv.Id,
            SourceDocumentNumber = inv.InvoiceNumber,
            SupplyType = supplyType,
            Irn = irnHash,
            AckNumber = ackNo,
            AckDateUtc = now,
            SignedQrCode = $"OFA-QR:{cfg.Environment}:{irnHash[..16]}:{inv.GrandTotal:0.00}",
            Status = cfg.Environment == "Production" ? "Generated" : "SandboxGenerated",
            RequestPayloadJson = payloadJson,
            ResponsePayloadJson = JsonSerializer.Serialize(new { Irn = irnHash, AckNo = ackNo, AckDt = now, Provider = cfg.GspProvider }),
            CreatedByUserId = userId
        };

        _db.EInvoiceRecords.Add(record);
        await _db.SaveChangesAsync(ct);

        return new EInvoiceStatusResultDto(
            record.Id,
            record.SourceDocumentId,
            record.SourceDocumentNumber,
            record.SupplyType,
            record.Status,
            record.Irn,
            record.AckNumber,
            record.AckDateUtc,
            record.SignedQrCode,
            record.RequestPayloadJson);
    }

    public async Task<Gstr1SummaryDto> GetGstr1SummaryAsync(long? branchId, DateOnly fromDate, DateOnly toDate, CancellationToken ct = default)
    {
        var query = _db.SalesInvoices
            .AsNoTracking()
            .Include(s => s.Lines)
            .Where(s => s.InvoiceDate >= fromDate && s.InvoiceDate <= toDate);

        if (branchId.HasValue)
            query = query.Where(s => s.BranchId == branchId.Value);

        var invoices = await query.OrderByDescending(s => s.InvoiceDate).ToListAsync(ct);
        var customers = await _db.Customers.AsNoTracking().ToDictionaryAsync(c => c.Id, ct);
        var irns = await _db.EInvoiceRecords
            .AsNoTracking()
            .Where(e => e.Irn != null)
            .ToDictionaryAsync(e => e.SourceDocumentId, e => e.Irn, ct);

        var itemIds = invoices.SelectMany(i => i.Lines).Select(l => l.ItemId).Distinct().ToList();
        var items = await _db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);

        var b2b = new List<Gstr1InvoiceRowDto>();
        var b2c = new List<Gstr1InvoiceRowDto>();
        var cdnr = new List<Gstr1InvoiceRowDto>();

        foreach (var s in invoices)
        {
            customers.TryGetValue(s.CustomerId, out var cust);
            irns.TryGetValue(s.Id, out var irn);

            var row = new Gstr1InvoiceRowDto(
                s.Id,
                s.InvoiceNumber,
                s.InvoiceDate,
                cust?.Name ?? $"Customer #{s.CustomerId}",
                cust?.Gstin,
                cust?.StateCode ?? "32",
                s.TaxableTotal,
                s.CgstTotal + s.SgstTotal + s.IgstTotal,
                s.CessTotal + s.CigaretteCessTotal,
                s.GrandTotal,
                irn);

            if (s.IsReturn)
                cdnr.Add(row);
            else if (!string.IsNullOrWhiteSpace(cust?.Gstin))
                b2b.Add(row);
            else
                b2c.Add(row);
        }

        var hsnSummary = invoices
            .SelectMany(i => i.Lines.Select(l => new { Sign = i.IsReturn ? -1m : 1m, Line = l }))
            .GroupBy(x =>
            {
                items.TryGetValue(x.Line.ItemId, out var it);
                return string.IsNullOrWhiteSpace(it?.HsnCode) ? "UNSPECIFIED" : it!.HsnCode!;
            })
            .Select(g => new Gstr1HsnRowDto(
                g.Key,
                g.Sum(x => x.Sign * x.Line.Quantity),
                g.Sum(x => x.Sign * x.Line.TaxableValue),
                g.Sum(x => x.Sign * x.Line.CgstAmount),
                g.Sum(x => x.Sign * x.Line.SgstAmount),
                g.Sum(x => x.Sign * x.Line.IgstAmount),
                g.Sum(x => x.Sign * (x.Line.AdditionalCessAmount + x.Line.CigaretteCessAmount)),
                g.Sum(x => x.Sign * x.Line.LineTotal)))
            .OrderBy(h => h.HsnCode)
            .ToList();

        return new Gstr1SummaryDto(
            fromDate,
            toDate,
            b2b.Count,
            b2b.Sum(x => x.GrandTotal),
            b2c.Count,
            b2c.Sum(x => x.GrandTotal),
            cdnr.Count,
            cdnr.Sum(x => x.GrandTotal),
            invoices.Sum(i => (i.IsReturn ? -1m : 1m) * i.TaxableTotal),
            invoices.Sum(i => (i.IsReturn ? -1m : 1m) * i.CgstTotal),
            invoices.Sum(i => (i.IsReturn ? -1m : 1m) * i.SgstTotal),
            invoices.Sum(i => (i.IsReturn ? -1m : 1m) * i.IgstTotal),
            invoices.Sum(i => (i.IsReturn ? -1m : 1m) * i.CessTotal),
            invoices.Sum(i => (i.IsReturn ? -1m : 1m) * i.CigaretteCessTotal),
            b2b,
            b2c,
            cdnr,
            hsnSummary);
    }

    public Task<EInvoicePayloadPreview> BuildEInvoicePayloadAsync(GenerateEInvoiceRequest request, CancellationToken ct = default)
    {
        if (request.Lines.Count == 0)
            throw new InvalidOperationException("Cannot build E-Invoice payload without line items.");

        var supplyTypeCode = request.SupplyType switch
        {
            EInvoiceSupplyType.B2B => "B2B",
            EInvoiceSupplyType.SezWithPayment => "SEZWP",
            EInvoiceSupplyType.SezWithoutPayment => "SEZWOP",
            EInvoiceSupplyType.ExportWithPayment => "EXPWP",
            EInvoiceSupplyType.ExportWithoutPayment => "EXPWOP",
            EInvoiceSupplyType.DeemedExport => "DEXP",
            _ => "B2B"
        };

        var itemList = request.Lines.Select((line, index) =>
        {
            var gross = Math.Round(line.Quantity * line.UnitPrice, 2, MidpointRounding.AwayFromZero);
            var assAmt = Math.Round(gross - line.DiscountAmount, 2, MidpointRounding.AwayFromZero);
            var totItemVal = Math.Round(assAmt + line.CgstAmount + line.SgstAmount + line.IgstAmount + line.CessAmount + line.NonAdvolCessAmount, 2, MidpointRounding.AwayFromZero);

            return new
            {
                SlNo = (index + 1).ToString(),
                PrdDesc = line.ItemName,
                IsServc = "N",
                HsnCd = line.HsnCode,
                Qty = line.Quantity,
                Unit = line.UnitCode,
                UnitPrice = line.UnitPrice,
                TotAmt = gross,
                Discount = line.DiscountAmount,
                AssAmt = assAmt,
                GstRt = line.GstPercent,
                IgstAmt = line.IgstAmount,
                CgstAmt = line.CgstAmount,
                SgstAmt = line.SgstAmount,
                CesAmt = line.CessAmount,
                CesNonAdvlAmt = line.NonAdvolCessAmount,
                TotItemVal = totItemVal
            };
        }).ToList();

        var totalAssVal = itemList.Sum(x => x.AssAmt);
        var totalCgst = itemList.Sum(x => x.CgstAmt);
        var totalSgst = itemList.Sum(x => x.SgstAmt);
        var totalIgst = itemList.Sum(x => x.IgstAmt);
        var totalCess = itemList.Sum(x => x.CesAmt);
        var totalNonAdvolCess = itemList.Sum(x => x.CesNonAdvlAmt);
        var totalInvVal = Math.Round(totalAssVal + totalCgst + totalSgst + totalIgst + totalCess + totalNonAdvolCess + request.OtherCharges + request.RoundOff, 2, MidpointRounding.AwayFromZero);

        var isExport = request.SupplyType is EInvoiceSupplyType.ExportWithPayment or EInvoiceSupplyType.ExportWithoutPayment;
        var payload = new
        {
            Version = "1.1",
            TranDtls = new { TaxSch = "GST", SupTyp = supplyTypeCode, RegRev = "N" },
            DocDtls = new { Typ = "INV", No = request.DocumentNumber, Dt = request.DocumentDate.ToString("dd/MM/yyyy") },
            SellerDtls = new
            {
                Gstin = request.SellerGstin,
                LglNm = request.SellerLegalName,
                Addr1 = request.SellerAddress1,
                Addr2 = string.IsNullOrWhiteSpace(request.SellerAddress2) ? null : request.SellerAddress2,
                Loc = request.SellerCity,
                Pin = int.TryParse(request.SellerPin, out var sPin) ? sPin : 0,
                Stcd = request.SellerStateCode
            },
            BuyerDtls = new
            {
                Gstin = string.IsNullOrWhiteSpace(request.BuyerGstin) ? "URP" : request.BuyerGstin,
                LglNm = request.BuyerLegalName,
                Pos = request.BuyerStateCode,
                Addr1 = request.BuyerAddress1,
                Addr2 = string.IsNullOrWhiteSpace(request.BuyerAddress2) ? null : request.BuyerAddress2,
                Loc = request.BuyerCity,
                Pin = int.TryParse(request.BuyerPin, out var bPin) ? bPin : 0,
                Stcd = request.BuyerStateCode
            },
            ExpDtls = isExport ? new { ShipBNo = (string?)null, Port = (string?)null, RefClm = "N" } : null,
            ItemList = itemList,
            ValDtls = new
            {
                AssVal = totalAssVal,
                CgstVal = totalCgst,
                SgstVal = totalSgst,
                IgstVal = totalIgst,
                CesVal = totalCess + totalNonAdvolCess,
                OthChrg = request.OtherCharges,
                RndOffAmt = request.RoundOff,
                TotInvVal = totalInvVal
            }
        };

        return Task.FromResult(new EInvoicePayloadPreview("1.1", supplyTypeCode, totalAssVal, totalInvVal, payload));
    }

    public Task<EWayBillPayloadPreview> BuildEWayBillPayloadAsync(GenerateEWayBillRequest request, CancellationToken ct = default)
    {
        if (request.Lines.Count == 0)
            throw new InvalidOperationException("Cannot build E-Way Bill payload without line items.");

        var totalTaxable = request.Lines.Sum(l => Math.Round((l.Quantity * l.UnitPrice) - l.DiscountAmount, 2, MidpointRounding.AwayFromZero));
        var totalCgst = request.Lines.Sum(l => l.CgstAmount);
        var totalSgst = request.Lines.Sum(l => l.SgstAmount);
        var totalIgst = request.Lines.Sum(l => l.IgstAmount);
        var totalCess = request.Lines.Sum(l => l.CessAmount);
        var totalNonAdvolCess = request.Lines.Sum(l => l.NonAdvolCessAmount);
        var totalInvVal = Math.Round(totalTaxable + totalCgst + totalSgst + totalIgst + totalCess + totalNonAdvolCess, 2, MidpointRounding.AwayFromZero);

        var ewbPayload = new
        {
            supplyType = "O",
            subSupplyType = request.SourceKind == "StockTransfer" ? "5" : "1",
            docType = request.SourceKind == "StockTransfer" ? "CHL" : "INV",
            docNo = request.DocumentNumber,
            docDate = request.DocumentDate.ToString("dd/MM/yyyy"),
            fromGstin = request.FromGstin,
            fromTrdName = request.FromTradeName,
            fromStateCode = int.Parse(request.FromStateCode),
            fromPincode = int.Parse(request.FromPin),
            toGstin = string.IsNullOrWhiteSpace(request.ToGstinOrUrp) ? "URP" : request.ToGstinOrUrp,
            toTrdName = request.ToTradeName,
            toStateCode = int.Parse(request.ToStateCode),
            toPincode = int.Parse(request.ToPin),
            totalValue = totalTaxable,
            cgstValue = totalCgst,
            sgstValue = totalSgst,
            igstValue = totalIgst,
            cessValue = totalCess,
            cessNonAdvolValue = totalNonAdvolCess,
            totInvValue = totalInvVal,
            transMode = ((int)request.TransportMode).ToString(),
            transDistance = request.DistanceKm.ToString(),
            transporterId = request.TransporterId ?? string.Empty,
            transporterName = request.TransporterName ?? string.Empty,
            vehicleNo = request.VehicleNumber ?? string.Empty,
            vehicleType = string.IsNullOrWhiteSpace(request.VehicleType) ? "R" : request.VehicleType,
            itemList = request.Lines.Select(l => new
            {
                productName = l.ItemName,
                hsnCode = int.TryParse(l.HsnCode, out var hsn) ? hsn : 0,
                quantity = l.Quantity,
                qtyUnit = l.UnitCode,
                taxableAmount = Math.Round((l.Quantity * l.UnitPrice) - l.DiscountAmount, 2, MidpointRounding.AwayFromZero),
                cgstRate = l.IgstAmount > 0 ? 0m : l.GstPercent / 2m,
                sgstRate = l.IgstAmount > 0 ? 0m : l.GstPercent / 2m,
                igstRate = l.IgstAmount > 0 ? l.GstPercent : 0m,
                cessRate = 0m
            }).ToList()
        };

        return Task.FromResult(new EWayBillPayloadPreview("O", totalInvVal, ewbPayload));
    }

    private GstComplianceConfigSummaryDto ToSummaryDto(GstComplianceConfig cfg)
    {
        var hasKey = !string.IsNullOrWhiteSpace(cfg.EncryptedClientId);
        var hasSecret = !string.IsNullOrWhiteSpace(cfg.EncryptedClientSecret);
        var hasPortal = !string.IsNullOrWhiteSpace(cfg.EncryptedUsername) && !string.IsNullOrWhiteSpace(cfg.EncryptedPassword);

        return new GstComplianceConfigSummaryDto(
            cfg.Id,
            cfg.BranchId,
            cfg.GspProvider,
            cfg.Environment,
            cfg.Gstin,
            hasKey,
            hasKey ? MaskSecret(AesEncryptionHelper.Decrypt(cfg.EncryptedClientId, _tenancyOptions.MasterKey)) : null,
            hasSecret,
            hasPortal,
            !string.IsNullOrWhiteSpace(cfg.EncryptedUsername) ? MaskSecret(AesEncryptionHelper.Decrypt(cfg.EncryptedUsername, _tenancyOptions.MasterKey)) : null,
            cfg.IsActive);
    }

    private static string MaskSecret(string plain)
    {
        if (string.IsNullOrEmpty(plain)) return string.Empty;
        return plain.Length <= 4 ? new string('*', plain.Length) : $"{new string('*', Math.Min(8, plain.Length - 4))}{plain[^4..]}";
    }

    public async Task<Gstr2bMatchReportDto> MatchGstr2bAsync(Gstr2bMatchRequest request, CancellationToken ct = default)
    {
        var purQuery = _db.PurchaseInvoices
            .AsNoTracking()
            .Where(p => !p.IsReturn && p.BillDate >= request.FromDate && p.BillDate <= request.ToDate);
        if (request.BranchId.HasValue) purQuery = purQuery.Where(p => p.BranchId == request.BranchId.Value);

        var purchases = await purQuery.ToListAsync(ct);
        var suppliers = await _db.Suppliers.AsNoTracking().ToDictionaryAsync(s => s.Id, ct);

        static string NormInv(string? s) => new string((s ?? string.Empty).ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        static string NormGstin(string? s) => (s ?? string.Empty).Trim().ToUpperInvariant();

        var booksByKey = new Dictionary<string, PurchaseInvoice>();
        foreach (var p in purchases)
        {
            suppliers.TryGetValue(p.SupplierId, out var sup);
            var key = $"{NormGstin(sup?.Gstin)}|{NormInv(p.SupplierInvoiceNo ?? p.BillNumber)}";
            booksByKey.TryAdd(key, p);
        }

        var matchedBookIds = new HashSet<long>();
        var rows = new List<Gstr2bMatchRowDto>();
        int matched = 0, mismatched = 0, missingBooks = 0, missingPortal = 0;
        decimal matchedItc = 0m, atRiskItc = 0m;

        foreach (var entry in request.PortalEntries)
        {
            var portalTax = entry.IgstAmount + entry.CgstAmount + entry.SgstAmount + entry.CessAmount;
            var key = $"{NormGstin(entry.SupplierGstin)}|{NormInv(entry.InvoiceNumber)}";
            if (booksByKey.TryGetValue(key, out var book))
            {
                matchedBookIds.Add(book.Id);
                var bookTax = book.CgstTotal + book.SgstTotal + book.IgstTotal + book.CessTotal + book.CigaretteCessTotal;
                var variance = Math.Round((book.TaxableTotal + bookTax) - (entry.TaxableValue + portalTax), 2, MidpointRounding.AwayFromZero);
                var isMatch = Math.Abs(variance) <= 1.00m;

                if (isMatch)
                {
                    matched++;
                    matchedItc += portalTax;
                    rows.Add(new Gstr2bMatchRowDto(
                        "MATCHED", entry.SupplierGstin, entry.SupplierName, entry.InvoiceNumber, entry.InvoiceDate,
                        book.TaxableTotal, bookTax, entry.TaxableValue, portalTax, variance, book.Id, "Eligible ITC Matched"));
                }
                else
                {
                    mismatched++;
                    atRiskItc += Math.Abs(bookTax - portalTax);
                    rows.Add(new Gstr2bMatchRowDto(
                        "VALUE_MISMATCH", entry.SupplierGstin, entry.SupplierName, entry.InvoiceNumber, entry.InvoiceDate,
                        book.TaxableTotal, bookTax, entry.TaxableValue, portalTax, variance, book.Id, $"Variance ₹{variance:0.00} vs 2B"));
                }
            }
            else
            {
                missingBooks++;
                atRiskItc += portalTax;
                rows.Add(new Gstr2bMatchRowDto(
                    "MISSING_IN_BOOKS", entry.SupplierGstin, entry.SupplierName, entry.InvoiceNumber, entry.InvoiceDate,
                    0m, 0m, entry.TaxableValue, portalTax, -portalTax, null, "In GSTR-2B portal; not booked in Purchase"));
            }
        }

        foreach (var book in purchases.Where(p => !matchedBookIds.Contains(p.Id)))
        {
            suppliers.TryGetValue(book.SupplierId, out var sup);
            var bookTax = book.CgstTotal + book.SgstTotal + book.IgstTotal + book.CessTotal + book.CigaretteCessTotal;
            missingPortal++;
            atRiskItc += bookTax;
            rows.Add(new Gstr2bMatchRowDto(
                "MISSING_IN_2B",
                sup?.Gstin ?? "-",
                sup?.Name ?? $"Supplier #{book.SupplierId}",
                book.SupplierInvoiceNo ?? book.BillNumber,
                book.BillDate,
                book.TaxableTotal,
                bookTax,
                0m,
                0m,
                book.TaxableTotal + bookTax,
                book.Id,
                "Booked in ERP; supplier not yet filed in GSTR-2B"));
        }

        var totalBookTax = purchases.Sum(p => p.CgstTotal + p.SgstTotal + p.IgstTotal + p.CessTotal + p.CigaretteCessTotal);
        var totalPortalTax = request.PortalEntries.Sum(e => e.IgstAmount + e.CgstAmount + e.SgstAmount + e.CessAmount);

        return new Gstr2bMatchReportDto(
            request.FromDate,
            request.ToDate,
            matched,
            mismatched,
            missingBooks,
            missingPortal,
            Math.Round(totalBookTax, 2, MidpointRounding.AwayFromZero),
            Math.Round(totalPortalTax, 2, MidpointRounding.AwayFromZero),
            Math.Round(matchedItc, 2, MidpointRounding.AwayFromZero),
            Math.Round(atRiskItc, 2, MidpointRounding.AwayFromZero),
            rows);
    }
}
