using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Services;

public sealed class OperationsService : IOperationsService
{
    private readonly TenantDbContext _db;
    private readonly ITransactionService _txService;
    private readonly IDocumentNumberingService _numbering;
    private readonly IPostingService _posting;
    private readonly IBatchStockService _batchStock;
    private readonly IClock _clock;

    public OperationsService(
        TenantDbContext db,
        ITransactionService txService,
        IDocumentNumberingService numbering,
        IPostingService posting,
        IClock clock,
        IBatchStockService? batchStock = null)
    {
        _db = db;
        _txService = txService;
        _numbering = numbering;
        _posting = posting;
        _clock = clock;
        _batchStock = batchStock ?? new BatchStockService(db, clock);
    }

    public async Task<SalesInvoice> ConvertSalesOrderToSaleAsync(
        long salesOrderId,
        long documentTypeId,
        long financialYearId,
        string paymentMode,
        long userId,
        CancellationToken ct = default)
    {
        var order = await _db.SalesOrders
            .Include(o => o.Lines)
            .FirstOrDefaultAsync(o => o.Id == salesOrderId, ct)
            ?? throw new InvalidOperationException("Sales order not found.");

        if (order.Status == "Converted" || order.Status == "Cancelled")
            throw new InvalidOperationException($"Sales order '{order.OrderNumber}' is already {order.Status}.");

        var remainingLines = order.Lines
            .Where(l => l.Quantity > l.FulfilledQuantity)
            .Select(l => new SalesLineInput(
                l.ItemId, order.GodownId, null, l.Quantity - l.FulfilledQuantity, 0m, l.UnitPrice, l.DiscountPercent))
            .ToList();

        if (remainingLines.Count == 0)
            throw new InvalidOperationException("Sales order has no unfulfilled quantities.");

        var invoice = await _txService.CreateSalesAsync(new CreateSalesRequest(
            order.BranchId,
            documentTypeId,
            financialYearId,
            order.Id,
            false,
            DateOnly.FromDateTime(_clock.UtcNow),
            order.CustomerId,
            order.GodownId,
            null,
            paymentMode,
            null,
            0m,
            0m,
            false,
            $"Converted from Order {order.OrderNumber}",
            remainingLines), userId, ct);

        foreach (var line in order.Lines)
            line.FulfilledQuantity = line.Quantity;

        order.Status = "Converted";
        await _db.SaveChangesAsync(ct);

        return invoice;
    }

    public async Task<StockTransfer> CreateStockTransferAsync(
        CreateStockTransferRequest request,
        long userId,
        CancellationToken ct = default)
    {
        if (request.Lines.Count == 0)
            throw new InvalidOperationException("Stock transfer requires at least one item.");
        if (request.SourceGodownId == request.TargetGodownId)
            throw new InvalidOperationException("Source and target godowns must be different.");

        var issued = await _numbering.IssueNextNumberAsync(request.DocumentTypeId, request.SourceBranchId, request.FinancialYearId, ct);

        var transfer = new StockTransfer
        {
            BranchId = request.SourceBranchId,
            DocumentTypeId = request.DocumentTypeId,
            FinancialYearId = request.FinancialYearId,
            TransferNumber = issued.FormattedNumber,
            TransferDate = request.TransferDate,
            SourceGodownId = request.SourceGodownId,
            TargetBranchId = request.TargetBranchId,
            TargetGodownId = request.TargetGodownId,
            Notes = request.Notes,
            CreatedByUserId = userId
        };

        foreach (var l in request.Lines)
        {
            var lineVal = Math.Round(l.Quantity * l.TransferRate, 2, MidpointRounding.AwayFromZero);
            transfer.Lines.Add(new StockTransferLine
            {
                ItemId = l.ItemId,
                BatchNo = l.BatchNo,
                Quantity = l.Quantity,
                TransferRate = l.TransferRate,
                LineTotal = lineVal
            });
        }

        transfer.TotalValue = transfer.Lines.Sum(x => x.LineTotal);
        _db.StockTransfers.Add(transfer);
        await _db.SaveChangesAsync(ct);

        foreach (var line in transfer.Lines)
        {
            // Deduct from source godown using FEFO/explicit batch allocation (never loses batch!)
            var allocations = await _batchStock.AllocateOutwardAsync(
                request.SourceBranchId, request.SourceGodownId, request.FinancialYearId, line.ItemId,
                line.BatchNo, request.TransferDate,
                "TransferOut", transfer.Id, transfer.TransferNumber,
                line.Quantity, line.TransferRate, BatchConsumptionStrategy.UnbatchedFirstThenFefo, true, ct);

            foreach (var alloc in allocations)
            {
                await _batchStock.RecordInwardAsync(
                    request.TargetBranchId, request.TargetGodownId, request.FinancialYearId, line.ItemId,
                    alloc.BatchNo, null, alloc.ExpiryDate, request.TransferDate,
                    "TransferIn", transfer.Id, transfer.TransferNumber,
                    alloc.QuantityAllocated, alloc.UnitCost, ct: ct);
            }
        }

        transfer.IsPosted = true;
        await _db.SaveChangesAsync(ct);
        return transfer;
    }

    public async Task<BillOfMaterial> CreateBomAsync(CreateBomRequest request, CancellationToken ct = default)
    {
        if (request.Materials.Count == 0)
            throw new InvalidOperationException("BOM requires at least one raw material.");

        var bom = new BillOfMaterial
        {
            Code = request.Code.Trim().ToUpperInvariant(),
            Name = request.Name.Trim(),
            FinishedItemId = request.FinishedItemId,
            StandardOutputQty = request.StandardOutputQty <= 0m ? 1m : request.StandardOutputQty,
            IsActive = true
        };

        foreach (var m in request.Materials)
            bom.Materials.Add(new BomMaterialLine { RawItemId = m.RawItemId, Quantity = m.Quantity, WastagePercent = m.WastagePercent });

        if (request.Overheads is { Count: > 0 })
        {
            foreach (var o in request.Overheads)
                bom.Overheads.Add(new BomOverheadLine { ExpenseLedgerId = o.ExpenseLedgerId, Amount = o.Amount });
        }

        _db.BillsOfMaterial.Add(bom);
        await _db.SaveChangesAsync(ct);
        return bom;
    }

    public async Task<ProductionEntry> PostProductionEntryAsync(
        CreateProductionEntryRequest request,
        long userId,
        CancellationToken ct = default)
    {
        if (request.ProducedQuantity <= 0m)
            throw new InvalidOperationException("Produced quantity must be positive.");

        var bom = await _db.BillsOfMaterial
            .AsNoTracking()
            .Include(b => b.Materials)
            .Include(b => b.Overheads)
            .FirstOrDefaultAsync(b => b.Id == request.BillOfMaterialId && b.IsActive, ct)
            ?? throw new InvalidOperationException("BOM not found or inactive.");

        var rawIds = bom.Materials.Select(m => m.RawItemId).Distinct().ToList();
        var rawItems = await _db.Items.AsNoTracking().Where(i => rawIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);

        var issued = await _numbering.IssueNextNumberAsync(request.DocumentTypeId, request.BranchId, request.FinancialYearId, ct);
        var scaleFactor = request.ProducedQuantity / bom.StandardOutputQty;

        var entry = new ProductionEntry
        {
            BranchId = request.BranchId,
            DocumentTypeId = request.DocumentTypeId,
            FinancialYearId = request.FinancialYearId,
            BillOfMaterialId = bom.Id,
            EntryNumber = issued.FormattedNumber,
            ProductionDate = request.ProductionDate,
            RawMaterialGodownId = request.RawMaterialGodownId,
            FinishedGoodsGodownId = request.FinishedGoodsGodownId,
            ProducedQuantity = request.ProducedQuantity,
            OutputBatchNo = request.OutputBatchNo,
            CreatedByUserId = userId
        };

        _db.ProductionEntries.Add(entry);
        await _db.SaveChangesAsync(ct);

        decimal totalMaterialCost = 0m;
        foreach (var mat in bom.Materials)
        {
            var requiredQty = Math.Round(mat.Quantity * scaleFactor * (1m + mat.WastagePercent / 100m), 4, MidpointRounding.AwayFromZero);
            var rawCost = rawItems.TryGetValue(mat.RawItemId, out var rItem)
                ? (rItem.LandingCost > 0m ? rItem.LandingCost : rItem.PurchaseRate)
                : 0m;

            totalMaterialCost += Math.Round(requiredQty * rawCost, 2, MidpointRounding.AwayFromZero);

            await _batchStock.AllocateOutwardAsync(
                request.BranchId, request.RawMaterialGodownId, request.FinancialYearId, mat.RawItemId,
                null, request.ProductionDate,
                "ProductionConsume", entry.Id, entry.EntryNumber,
                requiredQty, rawCost, BatchConsumptionStrategy.Fefo, true, ct);
        }

        var totalOverhead = Math.Round(bom.Overheads.Sum(o => o.Amount * scaleFactor), 2, MidpointRounding.AwayFromZero);
        var totalCost = totalMaterialCost + totalOverhead;
        var unitCost = Math.Round(totalCost / request.ProducedQuantity, 4, MidpointRounding.AwayFromZero);

        await _batchStock.RecordInwardAsync(
            request.BranchId, request.FinishedGoodsGodownId, request.FinancialYearId, bom.FinishedItemId,
            request.OutputBatchNo, null, null, request.ProductionDate,
            "ProductionOutput", entry.Id, entry.EntryNumber,
            request.ProducedQuantity, unitCost, ct: ct);

        entry.TotalMaterialCost = totalMaterialCost;
        entry.TotalOverheadCost = totalOverhead;
        entry.UnitProductionCost = unitCost;
        entry.IsPosted = true;
        await _db.SaveChangesAsync(ct);

        return entry;
    }
}
