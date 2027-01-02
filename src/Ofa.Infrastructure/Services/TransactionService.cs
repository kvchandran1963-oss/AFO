using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Application.Settings;
using Ofa.Common.Tax;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Services;

public sealed class TransactionService : ITransactionService
{
    private readonly TenantDbContext _db;
    private readonly IDocumentNumberingService _numbering;
    private readonly IApprovalService _approval;
    private readonly IPostingService _posting;
    private readonly IBatchStockService _batchStock;
    private readonly IBranchSyncEngine _branchSync;
    private readonly ISettingsService? _settingsService;

    public TransactionService(
        TenantDbContext db,
        IDocumentNumberingService numbering,
        IApprovalService approval,
        IPostingService posting,
        IBranchSyncEngine branchSync,
        IBatchStockService? batchStock = null,
        ISettingsService? settingsService = null)
    {
        _db = db;
        _numbering = numbering;
        _approval = approval;
        _posting = posting;
        _branchSync = branchSync;
        _batchStock = batchStock ?? new BatchStockService(db, new Common.Time.SystemUtcClock());
        _settingsService = settingsService;
    }

    public async Task<SalesOrder> CreateSalesOrderAsync(CreateSalesOrderRequest request, long userId, CancellationToken ct = default)
    {
        if (request.Lines.Count == 0) throw new InvalidOperationException("Sales order requires at least one line.");

        var branch = await _db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == request.BranchId, ct)
            ?? throw new InvalidOperationException("Branch not found.");
        var customer = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.CustomerId, ct)
            ?? throw new InvalidOperationException("Customer not found.");

        var itemIds = request.Lines.Select(l => l.ItemId).Distinct().ToList();
        var items = await _db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
        foreach (var lid in itemIds)
            if (!items.ContainsKey(lid)) throw new InvalidOperationException($"Item #{lid} not found.");
        var taxes = await _db.TaxMasters.AsNoTracking().ToDictionaryAsync(t => t.Id, ct);
        var cesses = await _db.CessMasters.AsNoTracking().ToDictionaryAsync(c => c.Id, ct);

        var settings = await ResolveCalculationSettingsAsync(request.BranchId, userId, CalculationDocumentKind.SalesOrder, ct);
        var calcInputs = request.Lines.Select(l =>
        {
            var item = items[l.ItemId];
            var gstPct = item.TaxMasterId.HasValue && taxes.TryGetValue(item.TaxMasterId.Value, out var t) ? t.TotalRatePercent : 0m;
            var addCess = item.CessMasterId.HasValue && cesses.TryGetValue(item.CessMasterId.Value, out var c) ? c : null;

            return new DocumentLineCalculationInput
            {
                ItemId = l.ItemId,
                ItemName = item.Name,
                Quantity = l.Quantity,
                Length = l.Length,
                Width = l.Width,
                PieceCount = l.PieceCount,
                UnitPrice = l.UnitPrice,
                Mrp = item.Mrp,
                MinSalesRate = item.MinimumRate,
                DiscountPercent = l.DiscountPercent,
                IsTaxInclusiveOverride = item.TaxIncludedInSalesRate ? true : null,
                TaxOnMrpOverride = item.TaxOnMrp ? true : null,
                GstPercent = gstPct,
                AdditionalCessType = addCess?.CalculationType ?? CessCalculationType.Percentage,
                AdditionalCessPercent = addCess?.RatePercent ?? 0m,
                AdditionalCessPerUnit = addCess?.FixedAmountPerUnit ?? 0m,
                CigaretteCessPercent = item.CigaretteCessPercent,
                CigaretteCessPerUnit = item.CigaretteCessPerUnit
            };
        }).ToList();

        var calc = DocumentCalculationEngine.Calculate(new DocumentCalculationRequest
        {
            DocumentKind = CalculationDocumentKind.SalesOrder,
            SellerStateCode = branch.StateCode,
            BuyerStateCode = customer.StateCode,
            GlobalDiscountPercent = request.GlobalDiscountPercent,
            BillDiscountPercent = request.BillDiscountPercent,
            BillDiscountAmount = request.BillDiscountAmount,
            OtherCharges = request.OtherCharges + request.CoolieAmount + request.FreightAmount,
            AdjustmentAmount = request.AdjustmentAmount,
            ExplicitRoundOff = request.RoundOff != 0m ? request.RoundOff : null,
            StrictValidation = true,
            Settings = settings,
            Lines = calcInputs
        });

        var number = await _numbering.IssueNextNumberAsync(request.DocumentTypeId, request.BranchId, request.FinancialYearId, ct);

        var order = new SalesOrder
        {
            BranchId = request.BranchId,
            DocumentTypeId = request.DocumentTypeId,
            FinancialYearId = request.FinancialYearId,
            OrderNumber = number.FormattedNumber,
            OrderDate = request.OrderDate,
            ExpectedDeliveryDate = request.ExpectedDeliveryDate,
            CustomerId = request.CustomerId,
            GodownId = request.GodownId,
            Notes = request.Notes,
            BillingName = request.BillingName,
            CustomerPhone = request.CustomerPhone,
            BillingAddress = request.BillingAddress,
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
            DueDate = request.DueDate,
            ReferenceNumber = request.ReferenceNumber,
            VehicleNumber = request.VehicleNumber,
            TransportMode = request.TransportMode,
            CoolieAmount = request.CoolieAmount,
            FreightAmount = request.FreightAmount,
            OtherCharges = calc.OtherCharges,
            RoundOff = calc.RoundOff + calc.AdjustmentAmount,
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
            var l = request.Lines[i];
            var r = calc.Lines[i];
            order.Lines.Add(new SalesOrderLine
            {
                ItemId = l.ItemId,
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

        var extraLedgerTotal = request.AdditionalLedgers?.Sum(x => x.TotalAmount) ?? 0m;
        order.TaxableTotal = calc.TaxableTotal;
        order.TaxTotal = calc.CgstTotal + calc.SgstTotal + calc.IgstTotal;
        order.CessTotal = calc.CessTotal + calc.CigaretteCessTotal;
        order.GrandTotal = Math.Max(0m, calc.GrandTotal + extraLedgerTotal);

        _db.SalesOrders.Add(order);
        await _db.SaveChangesAsync(ct);

        order.ApprovalStatus = await _approval.EvaluateAndTrackAsync(
            DocumentTransactionKind.SalesOrder, request.BranchId, order.Id, order.OrderNumber, order.GrandTotal, ct);
        await _db.SaveChangesAsync(ct);

        return order;
    }

    public async Task<SalesInvoice> CreateSalesAsync(CreateSalesRequest request, long userId, CancellationToken ct = default)
    {
        if (request.Lines.Count == 0) throw new InvalidOperationException("Sales invoice requires at least one line.");
        await EnsureFinancialYearOpenAsync(request.FinancialYearId, ct);

        var branch = await _db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == request.BranchId, ct)
            ?? throw new InvalidOperationException("Branch not found.");
        var customer = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.CustomerId, ct)
            ?? throw new InvalidOperationException("Customer not found.");

        var itemIds = request.Lines.Select(l => l.ItemId).Distinct().ToList();
        var items = await _db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
        foreach (var lid in itemIds)
            if (!items.ContainsKey(lid)) throw new InvalidOperationException($"Item #{lid} not found.");
        var taxes = await _db.TaxMasters.AsNoTracking().ToDictionaryAsync(t => t.Id, ct);
        var cesses = await _db.CessMasters.AsNoTracking().ToDictionaryAsync(c => c.Id, ct);

        var settings = await ResolveCalculationSettingsAsync(request.BranchId, userId, CalculationDocumentKind.Sales, ct);

        // Pre-load stock balances when Negative Stock is disallowed in tenant settings
        Dictionary<long, decimal>? stockByItem = null;
        if (!request.IsReturn && !settings.NegativeStockAllowed)
        {
            var balances = await _db.ItemStockBalances
                .AsNoTracking()
                .Where(s => s.BranchId == request.BranchId && itemIds.Contains(s.ItemId))
                .Select(s => new { s.ItemId, s.AvailableQuantity })
                .ToListAsync(ct);

            stockByItem = balances
                .GroupBy(s => s.ItemId)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.AvailableQuantity));
        }

        var calcInputs = request.Lines.Select(l =>
        {
            var item = items[l.ItemId];
            var gstPct = item.TaxMasterId.HasValue && taxes.TryGetValue(item.TaxMasterId.Value, out var tax) ? tax.TotalRatePercent : 0m;
            var addCess = item.CessMasterId.HasValue && cesses.TryGetValue(item.CessMasterId.Value, out var cess) ? cess : null;

            return new DocumentLineCalculationInput
            {
                ItemId = l.ItemId,
                ItemName = item.Name,
                Quantity = l.Quantity,
                FreeQuantity = l.FreeQuantity,
                Length = l.Length,
                Width = l.Width,
                PieceCount = l.PieceCount,
                UnitPrice = l.UnitPrice,
                Mrp = item.Mrp,
                MinSalesRate = item.MinimumRate,
                DiscountPercent = l.DiscountPercent,
                DiscountAmount = l.DiscountAmount,
                IsTaxInclusiveOverride = item.TaxIncludedInSalesRate ? true : null,
                TaxOnMrpOverride = item.TaxOnMrp ? true : null,
                GstPercent = gstPct,
                AdditionalCessType = addCess?.CalculationType ?? CessCalculationType.Percentage,
                AdditionalCessPercent = addCess?.RatePercent ?? 0m,
                AdditionalCessPerUnit = addCess?.FixedAmountPerUnit ?? 0m,
                CigaretteCessPercent = item.CigaretteCessPercent,
                CigaretteCessPerUnit = item.CigaretteCessPerUnit,
                AvailableStock = stockByItem is not null ? stockByItem.GetValueOrDefault(l.ItemId, 0m) : null
            };
        }).ToList();

        var calc = DocumentCalculationEngine.Calculate(new DocumentCalculationRequest
        {
            DocumentKind = CalculationDocumentKind.Sales,
            IsReturn = request.IsReturn,
            SellerStateCode = branch.StateCode,
            BuyerStateCode = customer.StateCode,
            GlobalDiscountPercent = request.GlobalDiscountPercent,
            BillDiscountPercent = request.BillDiscountPercent,
            BillDiscountAmount = request.BillDiscountAmount,
            OtherCharges = request.OtherCharges,
            AdjustmentAmount = request.AdjustmentAmount,
            ExplicitRoundOff = request.RoundOff != 0m ? request.RoundOff : null,
            StrictValidation = true,
            Settings = settings,
            Lines = calcInputs
        });

        var issued = await _numbering.IssueNextNumberAsync(request.DocumentTypeId, request.BranchId, request.FinancialYearId, ct);

        var invoice = new SalesInvoice
        {
            BranchId = request.BranchId,
            DocumentTypeId = request.DocumentTypeId,
            FinancialYearId = request.FinancialYearId,
            SalesOrderId = request.SalesOrderId,
            IsReturn = request.IsReturn,
            InvoiceNumber = issued.FormattedNumber,
            InvoiceDate = request.InvoiceDate,
            CustomerId = request.CustomerId,
            GodownId = request.GodownId,
            TransporterId = request.TransporterId,
            PaymentMode = request.PaymentMode,
            CostCentreId = request.CostCentreId,
            OtherCharges = calc.OtherCharges,
            RoundOff = calc.RoundOff + calc.AdjustmentAmount,
            Narration = request.Narration,
            BillingName = request.BillingName ?? customer.Name,
            CustomerPhone = request.CustomerPhone ?? customer.Phone,
            BillingAddress = request.BillingAddress ?? customer.AddressLine1,
            SupplyType = request.SupplyType,
            TaxMode = request.TaxMode,
            PriceTier = request.PriceTier,
            CashAmount = request.CashAmount,
            BankAmount = request.BankAmount,
            CreditAmount = request.CreditAmount,
            BankLedgerId = request.BankLedgerId,
            CashTendered = request.CashTendered,
            BalanceAmount = request.CashTendered > 0 ? Math.Max(0m, request.CashTendered - calc.GrandTotal) : 0m,
            AgentId = request.AgentId,
            SalesmanId = request.SalesmanId,
            AreaId = request.AreaId,
            RouteId = request.RouteId,
            PackedBy = request.PackedBy,
            PackingDetails = request.PackingDetails,
            DeliveryDate = request.DeliveryDate,
            DueDate = request.DueDate,
            ReferenceNumber = request.ReferenceNumber,
            VehicleNumber = request.VehicleNumber,
            TransportMode = request.TransportMode,
            CoolieAmount = request.CoolieAmount,
            FreightAmount = request.FreightAmount,
            EWayBillNumber = request.EWayBillNumber,
            EWayBillDate = request.EWayBillDate,
            ShippingName = request.ShippingName,
            ShippingAddress = request.ShippingAddress,
            ShippingGstin = request.ShippingGstin,
            ShippingStateCode = request.ShippingStateCode,
            ShippingTerms = request.ShippingTerms,
            PaymentTerms = request.PaymentTerms,
            CouponCode = request.CouponCode,
            CouponDiscount = request.CouponDiscount,
            RedeemPoints = request.RedeemPoints,
            RedeemAmount = request.RedeemAmount,
            ExchangeAmount = request.ExchangeAmount,
            ExchangeReference = request.ExchangeReference,
            AdditionalLedgersJson = request.AdditionalLedgers is { Count: > 0 } ? JsonSerializer.Serialize(request.AdditionalLedgers) : null,
            CreatedByUserId = userId
        };

        for (var i = 0; i < request.Lines.Count; i++)
        {
            var l = request.Lines[i];
            var r = calc.Lines[i];
            invoice.Lines.Add(new SalesInvoiceLine
            {
                ItemId = l.ItemId,
                GodownId = l.GodownId ?? request.GodownId,
                BatchNo = l.BatchNo,
                SerialOrChassisNo = l.SerialOrChassisNo,
                ExtraDetails = l.ExtraDetails,
                Quantity = r.EffectiveQuantity,
                FreeQuantity = r.EffectiveFreeQuantity,
                UnitPrice = r.EffectiveUnitPrice,
                DiscountPercent = r.LineDiscountPercent,
                DiscountAmount = r.TotalDiscountAmount,
                TaxableValue = r.TaxableValue,
                GstPercent = r.GstPercent,
                CgstAmount = r.CgstAmount,
                SgstAmount = r.SgstAmount,
                IgstAmount = r.IgstAmount,
                AdditionalCessAmount = r.AdditionalCessAmount + r.SpecialCessAmount,
                CigaretteCessAmount = r.CigaretteCessAmount,
                LineTotal = r.LineTotal
            });
        }

        invoice.TaxableTotal = calc.TaxableTotal;
        invoice.CgstTotal = calc.CgstTotal;
        invoice.SgstTotal = calc.SgstTotal;
        invoice.IgstTotal = calc.IgstTotal;
        invoice.CessTotal = calc.CessTotal;
        invoice.CigaretteCessTotal = calc.CigaretteCessTotal;
        invoice.GrandTotal = calc.GrandTotal;

        _db.SalesInvoices.Add(invoice);
        await _db.SaveChangesAsync(ct);

        var txKind = request.IsReturn ? DocumentTransactionKind.SalesReturn : DocumentTransactionKind.Sales;
        invoice.ApprovalStatus = await _approval.EvaluateAndTrackAsync(
            txKind, request.BranchId, invoice.Id, invoice.InvoiceNumber, invoice.GrandTotal, ct);

        if (invoice.ApprovalStatus != DocumentApprovalStatus.PendingApproval)
        {
            await PostSalesFinancialAndStockAsync(invoice, customer, items, ct);
        }

        if (request.TriggerBranchSync)
        {
            foreach (var l in invoice.Lines)
            {
                var item = items[l.ItemId];
                if (!item.IsBranchSyncEligible) continue;
                await _branchSync.EvaluateAndDispatchAsync(new BranchSyncInput(
                    request.BranchId, invoice.Id, invoice.OriginRecordId, BranchSyncEntityType.Sales,
                    item.Id, item.CategoryId, item.ItemTypeId, item.BrandId,
                    item.PurchaseRate, l.UnitPrice, item.LandingCost, item.Mrp), ct);
            }
        }

        await _db.SaveChangesAsync(ct);
        return invoice;
    }

    public async Task<PurchaseInvoice> CreatePurchaseAsync(CreatePurchaseRequest request, long userId, CancellationToken ct = default)
    {
        if (request.Lines.Count == 0) throw new InvalidOperationException("Purchase bill requires at least one line.");
        await EnsureFinancialYearOpenAsync(request.FinancialYearId, ct);

        var branch = await _db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == request.BranchId, ct)
            ?? throw new InvalidOperationException("Branch not found.");
        var supplier = await _db.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == request.SupplierId, ct)
            ?? throw new InvalidOperationException("Supplier not found.");

        var itemIds = request.Lines.Select(l => l.ItemId).Distinct().ToList();
        var items = await _db.Items.Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
        foreach (var lid in itemIds)
            if (!items.ContainsKey(lid)) throw new InvalidOperationException($"Item #{lid} not found.");
        var taxes = await _db.TaxMasters.AsNoTracking().ToDictionaryAsync(t => t.Id, ct);
        var cesses = await _db.CessMasters.AsNoTracking().ToDictionaryAsync(c => c.Id, ct);

        var settings = await ResolveCalculationSettingsAsync(request.BranchId, userId, CalculationDocumentKind.Purchase, ct);

        var calcInputs = request.Lines.Select(l =>
        {
            var item = items[l.ItemId];
            var gstPct = item.TaxMasterId.HasValue && taxes.TryGetValue(item.TaxMasterId.Value, out var tax) ? tax.TotalRatePercent : 0m;
            var addCess = item.CessMasterId.HasValue && cesses.TryGetValue(item.CessMasterId.Value, out var cess) ? cess : null;

            return new DocumentLineCalculationInput
            {
                ItemId = l.ItemId,
                ItemName = item.Name,
                Quantity = l.Quantity,
                FreeQuantity = l.FreeQuantity,
                UnitPrice = l.PurchaseRate,
                Mrp = l.Mrp > 0m ? l.Mrp : item.Mrp,
                RequestedSalesRate = l.SalesRate,
                MarginPercent = l.MarginPercent,
                DiscountPercent = l.DiscountPercent,
                DiscountAmount = l.DiscountAmount,
                TaxOnMrpOverride = item.TaxOnMrp ? true : null,
                GstPercent = gstPct,
                AdditionalCessType = addCess?.CalculationType ?? CessCalculationType.Percentage,
                AdditionalCessPercent = addCess?.RatePercent ?? 0m,
                AdditionalCessPerUnit = addCess?.FixedAmountPerUnit ?? 0m,
                CigaretteCessPercent = item.CigaretteCessPercent,
                CigaretteCessPerUnit = item.CigaretteCessPerUnit
            };
        }).ToList();

        var calc = DocumentCalculationEngine.Calculate(new DocumentCalculationRequest
        {
            DocumentKind = CalculationDocumentKind.Purchase,
            IsReturn = request.IsReturn,
            SellerStateCode = supplier.StateCode,
            BuyerStateCode = branch.StateCode,
            GlobalDiscountPercent = request.GlobalDiscountPercent,
            BillDiscountPercent = request.BillDiscountPercent,
            BillDiscountAmount = request.BillDiscountAmount,
            OtherCharges = request.OtherCharges,
            AdjustmentAmount = request.AdjustmentAmount,
            ExplicitRoundOff = request.RoundOff != 0m ? request.RoundOff : null,
            StrictValidation = true,
            Settings = settings,
            Lines = calcInputs
        });

        var issued = await _numbering.IssueNextNumberAsync(request.DocumentTypeId, request.BranchId, request.FinancialYearId, ct);

        var purchase = new PurchaseInvoice
        {
            BranchId = request.BranchId,
            DocumentTypeId = request.DocumentTypeId,
            FinancialYearId = request.FinancialYearId,
            IsReturn = request.IsReturn,
            BillNumber = issued.FormattedNumber,
            SupplierInvoiceNo = request.SupplierInvoiceNo,
            BillDate = request.BillDate,
            SupplierId = request.SupplierId,
            GodownId = request.GodownId,
            PaymentMode = request.PaymentMode,
            OtherCharges = calc.OtherCharges,
            RoundOff = calc.RoundOff + calc.AdjustmentAmount,
            Narration = request.Narration,
            CurrencyId = request.CurrencyId,
            ExchangeRate = request.ExchangeRate <= 0m ? 1m : request.ExchangeRate,
            CurrencyGrandTotal = Math.Round(calc.GrandTotal * (request.ExchangeRate <= 0m ? 1m : request.ExchangeRate), 2),
            DueDate = request.DueDate,
            CoolieAmount = request.CoolieAmount,
            FreightAmount = request.FreightAmount,
            CashAmount = request.CashAmount,
            BankAmount = request.BankAmount,
            CreditAmount = request.CreditAmount,
            BankLedgerId = request.BankLedgerId,
            AdditionalLedgersJson = request.AdditionalLedgers is { Count: > 0 } ? JsonSerializer.Serialize(request.AdditionalLedgers) : null,
            TaxMode = request.TaxMode,
            TransporterId = request.TransporterId,
            CostCentreId = request.CostCentreId,
            SalesmanId = request.SalesmanId,
            AreaId = request.AreaId,
            RouteId = request.RouteId,
            ReferenceNumber = request.ReferenceNumber,
            DeliveryDate = request.DeliveryDate,
            VehicleNumber = request.VehicleNumber,
            TransportMode = request.TransportMode,
            EWayBillNumber = request.EWayBillNumber,
            EWayBillDate = request.EWayBillDate,
            ShippingName = request.ShippingName,
            ShippingAddress = request.ShippingAddress,
            ShippingGstin = request.ShippingGstin,
            ShippingStateCode = request.ShippingStateCode,
            PaymentTerms = request.PaymentTerms,
            CreatedByUserId = userId
        };

        for (var i = 0; i < request.Lines.Count; i++)
        {
            var l = request.Lines[i];
            var r = calc.Lines[i];
            var item = items[l.ItemId];
            var effectiveSalesRate = r.SuggestedSalesRate > 0m ? r.SuggestedSalesRate : l.SalesRate;

            purchase.Lines.Add(new PurchaseInvoiceLine
            {
                ItemId = l.ItemId,
                GodownId = l.GodownId ?? request.GodownId,
                BatchNo = l.BatchNo,
                ExpiryDate = l.ExpiryDate,
                SerialOrChassisNo = l.SerialOrChassisNo,
                ExtraDetails = l.ExtraDetails,
                Quantity = r.EffectiveQuantity,
                FreeQuantity = r.EffectiveFreeQuantity,
                PurchaseRate = r.EffectiveUnitPrice,
                Mrp = l.Mrp,
                SalesRate = effectiveSalesRate,
                DiscountPercent = r.LineDiscountPercent,
                DiscountAmount = r.TotalDiscountAmount,
                TaxableValue = r.TaxableValue,
                GstPercent = r.GstPercent,
                CgstAmount = r.CgstAmount,
                SgstAmount = r.SgstAmount,
                IgstAmount = r.IgstAmount,
                AdditionalCessAmount = r.AdditionalCessAmount + r.SpecialCessAmount,
                CigaretteCessAmount = r.CigaretteCessAmount,
                LineTotal = r.LineTotal
            });

            // Only update Item master rates on normal Purchase (fixes legacy PHP PurchaseReturn bug)
            if (!request.IsReturn)
            {
                item.PurchaseRate = r.EffectiveUnitPrice;
                item.LandingCost = r.LandingCostPerUnit;
                if (effectiveSalesRate > 0m) item.SalesRate = effectiveSalesRate;
                if (l.Mrp > 0m) item.Mrp = l.Mrp;
            }
        }

        purchase.TaxableTotal = calc.TaxableTotal;
        purchase.CgstTotal = calc.CgstTotal;
        purchase.SgstTotal = calc.SgstTotal;
        purchase.IgstTotal = calc.IgstTotal;
        purchase.CessTotal = calc.CessTotal;
        purchase.CigaretteCessTotal = calc.CigaretteCessTotal;
        var purExtraTotal = request.AdditionalLedgers?.Sum(x => x.TotalAmount) ?? 0m;
        purchase.GrandTotal = calc.GrandTotal + purExtraTotal;

        _db.PurchaseInvoices.Add(purchase);
        await _db.SaveChangesAsync(ct);

        var txKind = request.IsReturn ? DocumentTransactionKind.PurchaseReturn : DocumentTransactionKind.Purchase;
        purchase.ApprovalStatus = await _approval.EvaluateAndTrackAsync(
            txKind, request.BranchId, purchase.Id, purchase.BillNumber, purchase.GrandTotal, ct);

        if (purchase.ApprovalStatus != DocumentApprovalStatus.PendingApproval)
        {
            await PostPurchaseFinancialAndStockAsync(purchase, supplier, ct);
        }

        await _db.SaveChangesAsync(ct);
        return purchase;
    }

    public async Task<Voucher> CreateVoucherAsync(CreateVoucherRequest request, long userId, CancellationToken ct = default)
    {
        if (request.Lines.Count < 2) throw new InvalidOperationException("Voucher requires at least two double-entry lines.");
        await EnsureFinancialYearOpenAsync(request.FinancialYearId, ct);

        var totalDr = request.Lines.Sum(l => l.DebitAmount);
        var totalCr = request.Lines.Sum(l => l.CreditAmount);
        if (totalDr <= 0m || Math.Round(totalDr, 2) != Math.Round(totalCr, 2))
            throw new InvalidOperationException($"Voucher debit ({totalDr:0.00}) must equal credit ({totalCr:0.00}).");

        var issued = await _numbering.IssueNextNumberAsync(request.DocumentTypeId, request.BranchId, request.FinancialYearId, ct);

        var voucher = new Voucher
        {
            BranchId = request.BranchId,
            DocumentTypeId = request.DocumentTypeId,
            FinancialYearId = request.FinancialYearId,
            VoucherType = request.VoucherType,
            VoucherNumber = issued.FormattedNumber,
            VoucherDate = request.VoucherDate,
            TotalAmount = totalDr,
            ReferenceNumber = request.ReferenceNumber,
            ChequeNumber = request.ChequeNumber,
            ChequeDate = request.ChequeDate,
            Narration = request.Narration,
            CreatedByUserId = userId
        };

        foreach (var line in request.Lines)
        {
            voucher.Lines.Add(new VoucherLine
            {
                LedgerId = line.LedgerId,
                CostCentreId = line.CostCentreId,
                DebitAmount = line.DebitAmount,
                CreditAmount = line.CreditAmount,
                LineNarration = line.LineNarration
            });
        }

        if (request.AgeingAllocations is { Count: > 0 })
        {
            foreach (var alloc in request.AgeingAllocations)
            {
                voucher.AgeingAllocations.Add(new BillAgeingAllocation
                {
                    BillAgeingId = alloc.BillAgeingId,
                    AllocatedAmount = alloc.AllocatedAmount
                });
            }
        }

        _db.Vouchers.Add(voucher);
        await _db.SaveChangesAsync(ct);

        var kind = request.VoucherType switch
        {
            VoucherType.Payment => DocumentTransactionKind.PaymentVoucher,
            VoucherType.Receipt => DocumentTransactionKind.ReceiptVoucher,
            VoucherType.Journal => DocumentTransactionKind.JournalVoucher,
            VoucherType.Contra => DocumentTransactionKind.ContraVoucher,
            VoucherType.CreditNote => DocumentTransactionKind.CreditNote,
            VoucherType.DebitNote => DocumentTransactionKind.DebitNote,
            _ => DocumentTransactionKind.JournalVoucher
        };

        voucher.ApprovalStatus = await _approval.EvaluateAndTrackAsync(
            kind, request.BranchId, voucher.Id, voucher.VoucherNumber, voucher.TotalAmount, ct);

        if (voucher.ApprovalStatus != DocumentApprovalStatus.PendingApproval)
        {
            var entries = voucher.Lines.Select(l => (l.LedgerId, l.CostCentreId, l.DebitAmount, l.CreditAmount)).ToList();
            await _posting.PostLedgerEntriesAsync(
                voucher.BranchId, voucher.FinancialYearId, voucher.VoucherDate,
                "Voucher", voucher.Id, voucher.VoucherNumber, voucher.Narration, entries, ct);

            foreach (var alloc in voucher.AgeingAllocations)
            {
                var ageing = await _db.BillAgeings.FirstOrDefaultAsync(a => a.Id == alloc.BillAgeingId, ct)
                    ?? throw new InvalidOperationException($"BillAgeing '{alloc.BillAgeingId}' not found.");

                ageing.SettledAmount += alloc.AllocatedAmount;
                if (ageing.SettledAmount >= ageing.BillAmount)
                    ageing.IsFullySettled = true;
            }

            voucher.IsPosted = true;
        }

        await _db.SaveChangesAsync(ct);
        return voucher;
    }

    private async Task PostSalesFinancialAndStockAsync(
        SalesInvoice invoice,
        Customer customer,
        Dictionary<long, Item> items,
        CancellationToken ct)
    {
        foreach (var line in invoice.Lines)
        {
            var totalQty = line.Quantity + line.FreeQuantity;
            var unitCost = items[line.ItemId].PurchaseRate;
            if (invoice.IsReturn)
            {
                await _batchStock.RecordInwardAsync(
                    invoice.BranchId, line.GodownId, invoice.FinancialYearId, line.ItemId,
                    line.BatchNo, null, null, invoice.InvoiceDate,
                    "SalesReturn", invoice.Id, invoice.InvoiceNumber,
                    totalQty, unitCost, ct: ct);
            }
            else
            {
                var allocations = await _batchStock.AllocateOutwardAsync(
                    invoice.BranchId, line.GodownId, invoice.FinancialYearId, line.ItemId,
                    line.BatchNo, invoice.InvoiceDate,
                    "Sales", invoice.Id, invoice.InvoiceNumber,
                    totalQty, unitCost, BatchConsumptionStrategy.UnbatchedFirstThenFefo, true, ct);

                // Stamp resolved FEFO/FIFO batch back onto SalesInvoiceLine when line had no manual batch
                if (string.IsNullOrWhiteSpace(line.BatchNo) && allocations.Count > 0)
                {
                    line.BatchNo = string.Join(",", allocations.Select(a => string.IsNullOrEmpty(a.BatchNo) ? "UNBATCHED" : a.BatchNo).Distinct());
                }
            }
        }

        var salesLedgerId = await GetLedgerIdByCodeAsync("SALES", ct);
        var cgstLedgerId = await GetLedgerIdByCodeAsync("CGST", ct);
        var sgstLedgerId = await GetLedgerIdByCodeAsync("SGST", ct);
        var igstLedgerId = await GetLedgerIdByCodeAsync("IGST", ct);
        var cessLedgerId = await GetLedgerIdByCodeAsync("CESS", ct);
        var cigCessLedgerId = await GetLedgerIdByCodeAsync("CIGCESS", ct);
        var roundOffLedgerId = invoice.RoundOff != 0m ? await GetLedgerIdByCodeAsync("ROUNDOFF", ct) : 0L;

        var partyLedgerId = invoice.PaymentMode == "Cash"
            ? await GetLedgerIdByCodeAsync("CASH", ct)
            : customer.LedgerId;

        var entries = new List<(long LedgerId, long? CostCentreId, decimal Debit, decimal Credit)>();
        if (!invoice.IsReturn)
        {
            entries.Add((partyLedgerId, invoice.CostCentreId, invoice.GrandTotal, 0m));
            entries.Add((salesLedgerId, invoice.CostCentreId, 0m, invoice.TaxableTotal + invoice.OtherCharges));
            entries.Add((cgstLedgerId, null, 0m, invoice.CgstTotal));
            entries.Add((sgstLedgerId, null, 0m, invoice.SgstTotal));
            entries.Add((igstLedgerId, null, 0m, invoice.IgstTotal));
            entries.Add((cessLedgerId, null, 0m, invoice.CessTotal));
            entries.Add((cigCessLedgerId, null, 0m, invoice.CigaretteCessTotal));
            if (invoice.RoundOff > 0m) entries.Add((roundOffLedgerId, null, 0m, invoice.RoundOff));
            else if (invoice.RoundOff < 0m) entries.Add((roundOffLedgerId, null, Math.Abs(invoice.RoundOff), 0m));

            if (invoice.PaymentMode == "Credit")
            {
                _db.BillAgeings.Add(new BillAgeing
                {
                    BranchId = invoice.BranchId,
                    FinancialYearId = invoice.FinancialYearId,
                    PartyLedgerId = customer.LedgerId,
                    AgeingType = "Receivable",
                    SourceType = "Sales",
                    SourceDocumentId = invoice.Id,
                    BillNumber = invoice.InvoiceNumber,
                    BillDate = invoice.InvoiceDate,
                    DueDate = invoice.InvoiceDate.AddDays(Math.Max(0, customer.CreditDays)),
                    BillAmount = invoice.GrandTotal
                });
            }
        }
        else
        {
            entries.Add((salesLedgerId, invoice.CostCentreId, invoice.TaxableTotal + invoice.OtherCharges, 0m));
            entries.Add((cgstLedgerId, null, invoice.CgstTotal, 0m));
            entries.Add((sgstLedgerId, null, invoice.SgstTotal, 0m));
            entries.Add((igstLedgerId, null, invoice.IgstTotal, 0m));
            entries.Add((cessLedgerId, null, invoice.CessTotal, 0m));
            entries.Add((cigCessLedgerId, null, invoice.CigaretteCessTotal, 0m));
            if (invoice.RoundOff > 0m) entries.Add((roundOffLedgerId, null, invoice.RoundOff, 0m));
            else if (invoice.RoundOff < 0m) entries.Add((roundOffLedgerId, null, 0m, Math.Abs(invoice.RoundOff)));
            entries.Add((partyLedgerId, invoice.CostCentreId, 0m, invoice.GrandTotal));
        }

        await _posting.PostLedgerEntriesAsync(
            invoice.BranchId, invoice.FinancialYearId, invoice.InvoiceDate,
            invoice.IsReturn ? "SalesReturn" : "Sales",
            invoice.Id, invoice.InvoiceNumber, invoice.Narration, entries, ct);

        invoice.IsPosted = true;
    }

    private async Task PostPurchaseFinancialAndStockAsync(
        PurchaseInvoice purchase,
        Supplier supplier,
        CancellationToken ct)
    {
        foreach (var line in purchase.Lines)
        {
            var totalQty = line.Quantity + line.FreeQuantity;
            if (purchase.IsReturn)
            {
                await _batchStock.AllocateOutwardAsync(
                    purchase.BranchId, line.GodownId, purchase.FinancialYearId, line.ItemId,
                    line.BatchNo, purchase.BillDate,
                    "PurchaseReturn", purchase.Id, purchase.BillNumber,
                    totalQty, line.PurchaseRate, BatchConsumptionStrategy.UnbatchedFirstThenFefo, true, ct);
            }
            else
            {
                await _batchStock.RecordInwardAsync(
                    purchase.BranchId, line.GodownId, purchase.FinancialYearId, line.ItemId,
                    line.BatchNo, null, line.ExpiryDate, purchase.BillDate,
                    "Purchase", purchase.Id, purchase.BillNumber,
                    totalQty, line.PurchaseRate, line.Mrp, line.SalesRate, ct: ct);
            }
        }

        var purLedgerId = await GetLedgerIdByCodeAsync("PURCHASE", ct);
        var cgstLedgerId = await GetLedgerIdByCodeAsync("CGST", ct);
        var sgstLedgerId = await GetLedgerIdByCodeAsync("SGST", ct);
        var igstLedgerId = await GetLedgerIdByCodeAsync("IGST", ct);
        var cessLedgerId = await GetLedgerIdByCodeAsync("CESS", ct);
        var cigCessLedgerId = await GetLedgerIdByCodeAsync("CIGCESS", ct);
        var roundOffLedgerId = purchase.RoundOff != 0m ? await GetLedgerIdByCodeAsync("ROUNDOFF", ct) : 0L;

        var partyLedgerId = purchase.PaymentMode == "Cash"
            ? await GetLedgerIdByCodeAsync("CASH", ct)
            : supplier.LedgerId;

        var entries = new List<(long LedgerId, long? CostCentreId, decimal Debit, decimal Credit)>();
        if (!purchase.IsReturn)
        {
            entries.Add((purLedgerId, null, purchase.TaxableTotal + purchase.OtherCharges, 0m));
            entries.Add((cgstLedgerId, null, purchase.CgstTotal, 0m));
            entries.Add((sgstLedgerId, null, purchase.SgstTotal, 0m));
            entries.Add((igstLedgerId, null, purchase.IgstTotal, 0m));
            entries.Add((cessLedgerId, null, purchase.CessTotal, 0m));
            entries.Add((cigCessLedgerId, null, purchase.CigaretteCessTotal, 0m));
            if (purchase.RoundOff > 0m) entries.Add((roundOffLedgerId, null, purchase.RoundOff, 0m));
            else if (purchase.RoundOff < 0m) entries.Add((roundOffLedgerId, null, 0m, Math.Abs(purchase.RoundOff)));
            entries.Add((partyLedgerId, null, 0m, purchase.GrandTotal));

            if (purchase.PaymentMode == "Credit")
            {
                _db.BillAgeings.Add(new BillAgeing
                {
                    BranchId = purchase.BranchId,
                    FinancialYearId = purchase.FinancialYearId,
                    PartyLedgerId = supplier.LedgerId,
                    AgeingType = "Payable",
                    SourceType = "Purchase",
                    SourceDocumentId = purchase.Id,
                    BillNumber = purchase.BillNumber,
                    BillDate = purchase.BillDate,
                    DueDate = purchase.BillDate.AddDays(Math.Max(0, supplier.CreditDays)),
                    BillAmount = purchase.GrandTotal
                });
            }
        }
        else
        {
            entries.Add((partyLedgerId, null, purchase.GrandTotal, 0m));
            entries.Add((purLedgerId, null, 0m, purchase.TaxableTotal + purchase.OtherCharges));
            entries.Add((cgstLedgerId, null, 0m, purchase.CgstTotal));
            entries.Add((sgstLedgerId, null, 0m, purchase.SgstTotal));
            entries.Add((igstLedgerId, null, 0m, purchase.IgstTotal));
            entries.Add((cessLedgerId, null, 0m, purchase.CessTotal));
            entries.Add((cigCessLedgerId, null, 0m, purchase.CigaretteCessTotal));
            if (purchase.RoundOff > 0m) entries.Add((roundOffLedgerId, null, 0m, purchase.RoundOff));
            else if (purchase.RoundOff < 0m) entries.Add((roundOffLedgerId, null, Math.Abs(purchase.RoundOff), 0m));
        }

        await _posting.PostLedgerEntriesAsync(
            purchase.BranchId, purchase.FinancialYearId, purchase.BillDate,
            purchase.IsReturn ? "PurchaseReturn" : "Purchase",
            purchase.Id, purchase.BillNumber, purchase.Narration, entries, ct);

        purchase.IsPosted = true;
    }

    private async Task<CalculationSettingsSnapshot> ResolveCalculationSettingsAsync(
        long branchId,
        long userId,
        CalculationDocumentKind kind,
        CancellationToken ct)
    {
        if (_settingsService is not null)
        {
            var resolved = await _settingsService.GetResolvedSettingsAsync(
                new SettingScopeContext(branchId, null, userId), ct);
            return CalculationSettingsMapper.FromResolved(resolved, kind);
        }

        // Fallback for isolated TenantDb unit tests: resolve directly from SettingEntries + SettingsCatalogue defaults
        var rows = await _db.SettingEntries
            .AsNoTracking()
            .Where(s => s.Scope == SettingScope.Company
                || (s.Scope == SettingScope.Branch && s.BranchId == branchId)
                || (s.Scope == SettingScope.User && s.UserId == userId))
            .ToListAsync(ct);

        var byKey = rows.GroupBy(r => r.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        var list = new List<ResolvedSettingDto>(SettingsCatalogue.All.Count);
        foreach (var def in SettingsCatalogue.All)
        {
            byKey.TryGetValue(def.Key, out var entries);
            var winning = entries?.FirstOrDefault(e => e.Scope == SettingScope.User && e.UserId == userId)
                ?? entries?.FirstOrDefault(e => e.Scope == SettingScope.Branch && e.BranchId == branchId)
                ?? entries?.FirstOrDefault(e => e.Scope == SettingScope.Company);

            var rawJson = winning?.ValueJson ?? def.DefaultValueJson;
            object? val = def.DataType switch
            {
                SettingDataType.Bool => JsonSerializer.Deserialize<bool>(rawJson),
                SettingDataType.Int => JsonSerializer.Deserialize<int>(rawJson),
                SettingDataType.Decimal or SettingDataType.Percent or SettingDataType.Money => JsonSerializer.Deserialize<decimal>(rawJson),
                SettingDataType.Text or SettingDataType.Enum => JsonSerializer.Deserialize<string>(rawJson),
                _ => JsonSerializer.Deserialize<JsonElement>(rawJson)
            };

            list.Add(new ResolvedSettingDto(
                def.Key, def.Section, def.Group, def.DataType, def.Icon, def.Label, def.LabelMl,
                def.Description, def.DescriptionMl, val, winning?.Scope, winning is not null,
                def.LegacyPhpKey, def.Options, def.AllowedScopes, def.Min, def.Max, def.RequiredModule, def.LockAfterFirstPosting));
        }

        return CalculationSettingsMapper.FromResolved(new ResolvedSettingsResponse(1, list), kind);
    }

    private async Task EnsureFinancialYearOpenAsync(long financialYearId, CancellationToken ct)
    {
        var fy = await _db.FinancialYears.AsNoTracking().FirstOrDefaultAsync(f => f.Id == financialYearId, ct);
        if (fy is not null && fy.IsClosed)
            throw new InvalidOperationException($"Financial Year '{fy.Code}' is closed/locked for new entries.");
    }

    private async Task<long> GetLedgerIdByCodeAsync(string code, CancellationToken ct)
    {
        return await _db.Ledgers.AsNoTracking()
            .Where(l => l.Code == code)
            .Select(l => l.Id)
            .FirstOrDefaultAsync(ct)
            is > 0 and var id
                ? id
                : throw new InvalidOperationException($"System ledger '{code}' is not configured.");
    }
}
