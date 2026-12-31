using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Tax;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Services;

public sealed class CommercialAndProductionExtrasService : ICommercialAndProductionExtrasService
{
    private readonly TenantDbContext _db;
    private readonly IDocumentNumberingService _numbering;
    private readonly ITransactionService _txService;
    private readonly IBatchStockService _batchStock;
    private readonly IClock _clock;

    public CommercialAndProductionExtrasService(
        TenantDbContext db,
        IDocumentNumberingService numbering,
        ITransactionService txService,
        IBatchStockService batchStock,
        IClock clock)
    {
        _db = db;
        _numbering = numbering;
        _txService = txService;
        _batchStock = batchStock;
        _clock = clock;
    }

    // ============================================================
    // 1. QUOTATIONS, DELIVERY NOTES & LOADSHEETS
    // ============================================================
    public async Task<SalesQuotation> CreateQuotationAsync(CreateQuotationRequest request, long userId, CancellationToken ct = default)
    {
        if (request.Lines.Count == 0) throw new InvalidOperationException("Quotation requires at least one line.");

        var branch = await _db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == request.BranchId, ct)
            ?? throw new InvalidOperationException("Branch not found.");
        var cust = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.CustomerId, ct)
            ?? throw new InvalidOperationException("Customer not found.");

        var itemIds = request.Lines.Select(l => l.ItemId).Distinct().ToList();
        var items = await _db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
        foreach (var lid in itemIds)
            if (!items.ContainsKey(lid)) throw new InvalidOperationException($"Item #{lid} not found.");
        var taxes = await _db.TaxMasters.AsNoTracking().ToDictionaryAsync(t => t.Id, ct);

        var calc = DocumentCalculationEngine.Calculate(new DocumentCalculationRequest
        {
            DocumentKind = CalculationDocumentKind.SalesOrder,
            SellerStateCode = branch.StateCode,
            BuyerStateCode = cust.StateCode,
            GlobalDiscountPercent = request.GlobalDiscountPercent,
            BillDiscountPercent = request.BillDiscountPercent,
            OtherCharges = request.OtherCharges + request.CoolieAmount + request.FreightAmount,
            Lines = request.Lines.Select(l =>
            {
                var item = items[l.ItemId];
                var gstPct = item.TaxMasterId.HasValue && taxes.TryGetValue(item.TaxMasterId.Value, out var t) ? t.TotalRatePercent : 0m;
                return new DocumentLineCalculationInput
                {
                    ItemId = l.ItemId,
                    ItemName = item.Name,
                    Quantity = l.Quantity,
                    Length = l.Length,
                    Width = l.Width,
                    PieceCount = l.PieceCount,
                    UnitPrice = l.UnitPrice,
                    DiscountPercent = l.DiscountPercent,
                    GstPercent = gstPct
                };
            }).ToList()
        });

        var extraTotal = request.AdditionalLedgers?.Sum(x => x.TotalAmount) ?? 0m;
        var issued = await _numbering.IssueNextNumberAsync(request.DocumentTypeId, request.BranchId, request.FinancialYearId, ct);
        var quotation = new SalesQuotation
        {
            BranchId = request.BranchId,
            DocumentTypeId = request.DocumentTypeId,
            FinancialYearId = request.FinancialYearId,
            QuotationNumber = issued.FormattedNumber,
            QuotationDate = request.QuotationDate,
            ValidUntilDate = request.ValidUntilDate,
            CustomerId = request.CustomerId,
            GodownId = request.GodownId,
            TaxableTotal = calc.TaxableTotal,
            TaxTotal = calc.CgstTotal + calc.SgstTotal + calc.IgstTotal,
            CessTotal = calc.CessTotal + calc.CigaretteCessTotal,
            RoundOff = calc.RoundOff,
            GrandTotal = calc.GrandTotal + extraTotal,
            Notes = request.Notes,
            BillingName = request.BillingName,
            CustomerPhone = request.CustomerPhone,
            SupplyType = request.SupplyType,
            TaxMode = request.TaxMode,
            PriceTier = request.PriceTier,
            PaymentMode = request.PaymentMode,
            TransporterId = request.TransporterId,
            CostCentreId = request.CostCentreId,
            AgentId = request.AgentId,
            SalesmanId = request.SalesmanId,
            AreaId = request.AreaId,
            RouteId = request.RouteId,
            ReferenceNumber = request.ReferenceNumber,
            VehicleNumber = request.VehicleNumber,
            TransportMode = request.TransportMode,
            CoolieAmount = request.CoolieAmount,
            FreightAmount = request.FreightAmount,
            OtherCharges = calc.OtherCharges,
            ShippingName = request.ShippingName,
            ShippingAddress = request.ShippingAddress,
            ShippingGstin = request.ShippingGstin,
            ShippingStateCode = request.ShippingStateCode,
            PaymentTerms = request.PaymentTerms,
            AdditionalLedgersJson = request.AdditionalLedgers is { Count: > 0 } ? JsonSerializer.Serialize(request.AdditionalLedgers) : null,
            CreatedByUserId = userId
        };

        for (var i = 0; i < request.Lines.Count; i++)
        {
            var r = calc.Lines[i];
            quotation.Lines.Add(new SalesQuotationLine
            {
                ItemId = request.Lines[i].ItemId,
                Quantity = r.EffectiveQuantity,
                UnitPrice = r.EffectiveUnitPrice,
                DiscountPercent = r.LineDiscountPercent,
                GstPercent = r.GstPercent,
                CgstAmount = r.CgstAmount,
                SgstAmount = r.SgstAmount,
                IgstAmount = r.IgstAmount,
                CessAmount = r.TotalCessAmount,
                LineTotal = r.LineTotal
            });
        }

        _db.SalesQuotations.Add(quotation);
        await _db.SaveChangesAsync(ct);
        return quotation;
    }

    public async Task<SalesInvoice> ConvertQuotationToSalesAsync(
        long quotationId, long documentTypeId, long financialYearId, string paymentMode, long userId, CancellationToken ct = default)
    {
        var q = await _db.SalesQuotations.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == quotationId, ct)
            ?? throw new InvalidOperationException($"Quotation #{quotationId} not found.");
        if (q.Status == "Converted" || q.ConvertedSalesInvoiceId.HasValue)
            throw new InvalidOperationException($"Quotation '{q.QuotationNumber}' is already converted.");

        var inv = await _txService.CreateSalesAsync(new CreateSalesRequest(
            q.BranchId,
            documentTypeId,
            financialYearId,
            null,
            false,
            DateOnly.FromDateTime(_clock.UtcNow),
            q.CustomerId,
            q.GodownId,
            q.TransporterId,
            string.IsNullOrWhiteSpace(q.PaymentMode) ? paymentMode : q.PaymentMode,
            q.CostCentreId,
            q.OtherCharges,
            q.RoundOff,
            false,
            q.Notes ?? $"Converted from Quotation {q.QuotationNumber}",
            q.Lines.Select(l => new SalesLineInput(l.ItemId, q.GodownId, null, l.Quantity, 0m, l.UnitPrice, l.DiscountPercent)).ToList(),
            BillingName: q.BillingName,
            CustomerPhone: q.CustomerPhone,
            SupplyType: q.SupplyType,
            TaxMode: q.TaxMode,
            PriceTier: q.PriceTier,
            AgentId: q.AgentId,
            SalesmanId: q.SalesmanId,
            AreaId: q.AreaId,
            RouteId: q.RouteId,
            ReferenceNumber: q.ReferenceNumber,
            VehicleNumber: q.VehicleNumber,
            TransportMode: q.TransportMode,
            CoolieAmount: q.CoolieAmount,
            FreightAmount: q.FreightAmount,
            ShippingName: q.ShippingName,
            ShippingAddress: q.ShippingAddress,
            ShippingGstin: q.ShippingGstin,
            ShippingStateCode: q.ShippingStateCode,
            PaymentTerms: q.PaymentTerms), userId, ct);

        q.Status = "Converted";
        q.ConvertedSalesInvoiceId = inv.Id;
        await _db.SaveChangesAsync(ct);
        return inv;
    }

    public async Task<DeliveryNote> CreateDeliveryNoteAsync(CreateDeliveryNoteRequest request, long userId, CancellationToken ct = default)
    {
        if (request.Lines.Count == 0) throw new InvalidOperationException("Delivery note requires at least one line.");

        var issued = await _numbering.IssueNextNumberAsync(request.DocumentTypeId, request.BranchId, request.FinancialYearId, ct);
        var dn = new DeliveryNote
        {
            BranchId = request.BranchId,
            DocumentTypeId = request.DocumentTypeId,
            FinancialYearId = request.FinancialYearId,
            DeliveryNumber = issued.FormattedNumber,
            DeliveryDate = request.DeliveryDate,
            CustomerId = request.CustomerId,
            GodownId = request.GodownId,
            TransporterId = request.TransporterId,
            VehicleNumber = request.VehicleNumber,
            DeliverySiteAddress = request.DeliverySiteAddress,
            Remarks = request.Remarks,
            CreatedByUserId = userId
        };

        foreach (var l in request.Lines)
        {
            dn.Lines.Add(new DeliveryNoteLine
            {
                ItemId = l.ItemId,
                BatchNo = l.BatchNo,
                Quantity = l.Quantity,
                UnitRate = l.UnitRate
            });
        }

        _db.DeliveryNotes.Add(dn);
        await _db.SaveChangesAsync(ct);

        foreach (var l in dn.Lines)
        {
            await _batchStock.AllocateOutwardAsync(
                dn.BranchId, dn.GodownId, dn.FinancialYearId, l.ItemId,
                l.BatchNo, dn.DeliveryDate, "DeliveryNote", dn.Id, dn.DeliveryNumber,
                l.Quantity, l.UnitRate, BatchConsumptionStrategy.UnbatchedFirstThenFefo, true, ct);
        }

        await _db.SaveChangesAsync(ct);
        return dn;
    }

    public async Task<Loadsheet> CreateLoadsheetAsync(CreateLoadsheetRequest request, long userId, CancellationToken ct = default)
    {
        if (request.Invoices.Count == 0) throw new InvalidOperationException("Loadsheet requires at least one sales invoice.");

        var invIds = request.Invoices.Select(i => i.SalesInvoiceId).Distinct().ToList();
        var invMap = await _db.SalesInvoices.AsNoTracking().Where(s => invIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);

        var count = await _db.Loadsheets.CountAsync(l => l.BranchId == request.BranchId, ct);
        var ls = new Loadsheet
        {
            BranchId = request.BranchId,
            LoadsheetNumber = $"LS/{request.DispatchDate:yyyyMMdd}/{count + 1:D3}",
            DispatchDate = request.DispatchDate,
            RouteName = request.RouteName,
            DriverName = request.DriverName,
            VehicleNumber = request.VehicleNumber,
            TransporterId = request.TransporterId,
            Status = "Planned",
            CreatedByUserId = userId
        };

        foreach (var item in request.Invoices)
        {
            if (!invMap.TryGetValue(item.SalesInvoiceId, out var inv))
                throw new InvalidOperationException($"Sales invoice #{item.SalesInvoiceId} not found.");
            ls.Invoices.Add(new LoadsheetInvoiceLink
            {
                SalesInvoiceId = item.SalesInvoiceId,
                PackageCount = Math.Max(1, item.PackageCount),
                DeliveryRemarks = item.DeliveryRemarks
            });
            ls.TotalPackages += Math.Max(1, item.PackageCount);
            ls.TotalLoadValue += inv.GrandTotal;
        }

        _db.Loadsheets.Add(ls);
        await _db.SaveChangesAsync(ct);
        return ls;
    }

    // ============================================================
    // 2. PRODUCTION JOB CARDS, STAGES & MATERIAL ISSUES
    // ============================================================
    public async Task<ProductionJobCard> CreateJobCardAsync(CreateJobCardRequest request, long userId, CancellationToken ct = default)
    {
        var count = await _db.ProductionJobCards.CountAsync(j => j.BranchId == request.BranchId, ct);
        var jc = new ProductionJobCard
        {
            BranchId = request.BranchId,
            JobCardNumber = $"JC/{request.ScheduledDate:yyyy}/{count + 1:D4}",
            ScheduledDate = request.ScheduledDate,
            BillOfMaterialId = request.BillOfMaterialId,
            ProcessTypeId = request.ProcessTypeId,
            GradeId = request.GradeId,
            PlannedQuantity = request.PlannedQuantity,
            StageName = "Queued",
            Status = "Open",
            AssignedWorkerName = request.AssignedWorkerName,
            Notes = request.Notes,
            CreatedByUserId = userId
        };
        _db.ProductionJobCards.Add(jc);
        await _db.SaveChangesAsync(ct);
        return jc;
    }

    public async Task<ProductionJobCard> AdvanceJobCardAsync(long jobCardId, AdvanceJobCardStageRequest request, CancellationToken ct = default)
    {
        var jc = await _db.ProductionJobCards.FirstOrDefaultAsync(j => j.Id == jobCardId, ct)
            ?? throw new InvalidOperationException($"Job card #{jobCardId} not found.");
        jc.StageName = request.StageName.Trim();
        jc.Status = request.Status.Trim();
        jc.CompletedQuantity = request.CompletedQuantity;
        jc.WastageQuantity = request.WastageQuantity;
        await _db.SaveChangesAsync(ct);
        return jc;
    }

    public async Task<MaterialIssue> IssueMaterialsAsync(CreateMaterialIssueRequest request, long userId, CancellationToken ct = default)
    {
        if (request.Lines.Count == 0) throw new InvalidOperationException("Material issue requires at least one line.");

        var itemIds = request.Lines.Select(l => l.RawItemId).Distinct().ToList();
        var items = await _db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);

        var issued = await _numbering.IssueNextNumberAsync(request.DocumentTypeId, request.BranchId, request.FinancialYearId, ct);
        var issue = new MaterialIssue
        {
            BranchId = request.BranchId,
            DocumentTypeId = request.DocumentTypeId,
            FinancialYearId = request.FinancialYearId,
            IssueNumber = issued.FormattedNumber,
            IssueDate = request.IssueDate,
            FromGodownId = request.FromGodownId,
            JobCardId = request.JobCardId,
            IssuedToDepartment = request.IssuedToDepartment,
            Remarks = request.Remarks,
            CreatedByUserId = userId
        };

        foreach (var l in request.Lines)
        {
            var item = items[l.RawItemId];
            var cost = item.LandingCost > 0m ? item.LandingCost : item.PurchaseRate;
            var lineCost = Math.Round(l.IssuedQuantity * cost, 2, MidpointRounding.AwayFromZero);
            issue.Lines.Add(new MaterialIssueLine
            {
                RawItemId = l.RawItemId,
                BatchNo = l.BatchNo,
                IssuedQuantity = l.IssuedQuantity,
                UnitCost = cost,
                LineCost = lineCost
            });
            issue.TotalCost += lineCost;
        }

        _db.MaterialIssues.Add(issue);
        await _db.SaveChangesAsync(ct);

        foreach (var line in issue.Lines)
        {
            await _batchStock.AllocateOutwardAsync(
                issue.BranchId, issue.FromGodownId, issue.FinancialYearId, line.RawItemId,
                line.BatchNo, issue.IssueDate, "MaterialIssue", issue.Id, issue.IssueNumber,
                line.IssuedQuantity, line.UnitCost, BatchConsumptionStrategy.Fefo, true, ct);
        }

        await _db.SaveChangesAsync(ct);
        return issue;
    }

    // ============================================================
    // 3. PRICE LISTS, MULTI-UOM CONVERSION & KIT BUNDLES
    // ============================================================
    public async Task<PriceList> UpsertPriceListAsync(UpsertPriceListRequest request, CancellationToken ct = default)
    {
        PriceList entity;
        if (request.Id.HasValue && request.Id.Value > 0)
        {
            entity = await _db.PriceLists.Include(p => p.Items).FirstOrDefaultAsync(p => p.Id == request.Id.Value, ct)
                ?? throw new InvalidOperationException("Price list not found.");
            _db.PriceListItems.RemoveRange(entity.Items);
            entity.Items.Clear();
        }
        else
        {
            entity = new PriceList();
            _db.PriceLists.Add(entity);
        }

        entity.Code = request.Code.Trim().ToUpperInvariant();
        entity.Name = request.Name.Trim();
        entity.ScopeType = request.ScopeType.Trim();
        entity.CustomerId = request.CustomerId;
        entity.CategoryId = request.CategoryId;
        entity.ValidFrom = request.ValidFrom;
        entity.ValidTo = request.ValidTo;
        entity.IsActive = true;

        foreach (var i in request.Items)
        {
            entity.Items.Add(new PriceListItem
            {
                ItemId = i.ItemId,
                MinimumQuantity = Math.Max(0.001m, i.MinimumQuantity),
                Rate = i.Rate,
                DiscountPercent = i.DiscountPercent
            });
        }

        await _db.SaveChangesAsync(ct);
        return entity;
    }

    public async Task<ResolvedItemPriceDto> ResolveEffectivePriceAsync(
        long itemId, long? customerId, decimal quantity, long? secondaryUnitId, DateOnly asOfDate, CancellationToken ct = default)
    {
        var item = await _db.Items.AsNoTracking().FirstOrDefaultAsync(i => i.Id == itemId, ct)
            ?? throw new InvalidOperationException($"Item #{itemId} not found.");

        decimal factor = 1m;
        decimal? unitOverrideRate = null;
        if (secondaryUnitId.HasValue && secondaryUnitId.Value != item.BaseUnitId)
        {
            var conv = await _db.ItemUnitConversions.AsNoTracking()
                .FirstOrDefaultAsync(c => c.ItemId == itemId && c.SecondaryUnitId == secondaryUnitId.Value && c.IsActive, ct);
            if (conv is not null)
            {
                factor = conv.ConversionFactorToBase;
                unitOverrideRate = conv.OverrideSalesRate;
            }
        }

        var activeLists = await _db.PriceLists.AsNoTracking()
            .Include(p => p.Items)
            .Where(p => p.IsActive
                && (p.ValidFrom == null || p.ValidFrom <= asOfDate)
                && (p.ValidTo == null || p.ValidTo >= asOfDate)
                && p.Items.Any(pi => pi.ItemId == itemId && pi.MinimumQuantity <= quantity))
            .ToListAsync(ct);

        // Precedence: 1. Customer Price List -> 2. Category Price List -> 3. General Price List -> 4. Multi-UOM Rate -> 5. Item.SalesRate
        var customerMatch = customerId.HasValue
            ? activeLists.FirstOrDefault(p => p.ScopeType == "Customer" && p.CustomerId == customerId.Value)
            : null;
        var categoryMatch = activeLists.FirstOrDefault(p => p.ScopeType == "Category" && p.CategoryId == item.CategoryId);
        var generalMatch = activeLists.FirstOrDefault(p => p.ScopeType == "General");

        var winningList = customerMatch ?? categoryMatch ?? generalMatch;
        if (winningList is not null)
        {
            var row = winningList.Items
                .Where(pi => pi.ItemId == itemId && pi.MinimumQuantity <= quantity)
                .OrderByDescending(pi => pi.MinimumQuantity)
                .First();
            return new ResolvedItemPriceDto(itemId, row.Rate * factor, row.DiscountPercent, factor, $"PriceList:{winningList.Name}");
        }

        if (unitOverrideRate.HasValue)
            return new ResolvedItemPriceDto(itemId, unitOverrideRate.Value, 0m, factor, "MultiUomRate");

        return new ResolvedItemPriceDto(itemId, Math.Round(item.SalesRate * factor, 2, MidpointRounding.AwayFromZero), 0m, factor, "ItemMaster");
    }

    public async Task<KitBundle> CreateKitBundleAsync(CreateKitBundleRequest request, CancellationToken ct = default)
    {
        if (request.Components.Count == 0) throw new InvalidOperationException("Kit bundle requires at least one component item.");

        var kit = new KitBundle
        {
            Code = request.Code.Trim().ToUpperInvariant(),
            Name = request.Name.Trim(),
            BundleSalesRate = request.BundleSalesRate,
            TaxMasterId = request.TaxMasterId,
            AutoDeductComponentsOnSale = request.AutoDeductComponentsOnSale,
            IsActive = true
        };
        foreach (var c in request.Components)
        {
            kit.Components.Add(new KitBundleItem
            {
                ComponentItemId = c.ComponentItemId,
                QuantityPerKit = c.QuantityPerKit
            });
        }
        _db.KitBundles.Add(kit);
        await _db.SaveChangesAsync(ct);
        return kit;
    }

    public async Task<int> DeductKitComponentsAsync(
        long kitBundleId, long branchId, long godownId, long financialYearId, decimal kitQuantity, DateOnly date, string referenceNo, long userId, CancellationToken ct = default)
    {
        var kit = await _db.KitBundles.Include(k => k.Components).FirstOrDefaultAsync(k => k.Id == kitBundleId, ct)
            ?? throw new InvalidOperationException($"Kit bundle #{kitBundleId} not found.");

        if (!kit.AutoDeductComponentsOnSale || kitQuantity <= 0m) return 0;

        var compIds = kit.Components.Select(c => c.ComponentItemId).Distinct().ToList();
        var items = await _db.Items.AsNoTracking().Where(i => compIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);

        foreach (var comp in kit.Components)
        {
            var qtyToDeduct = Math.Round(kitQuantity * comp.QuantityPerKit, 4, MidpointRounding.AwayFromZero);
            var cost = items.TryGetValue(comp.ComponentItemId, out var it) ? it.PurchaseRate : 0m;
            await _batchStock.AllocateOutwardAsync(
                branchId, godownId, financialYearId, comp.ComponentItemId,
                null, date, "KitSale", kit.Id, referenceNo,
                qtyToDeduct, cost, BatchConsumptionStrategy.UnbatchedFirstThenFefo, true, ct);
        }

        await _db.SaveChangesAsync(ct);
        return kit.Components.Count;
    }
}
