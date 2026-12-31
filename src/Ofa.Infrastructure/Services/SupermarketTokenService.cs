using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Tenant;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Services;

/// <summary>
/// Supermarket 6-Floor Token Engine:
/// Supports Barcode Card, QR Slip, Customer Phone, RFID Basket, and Offline Floor Sync.
/// Merges all floors into 1 consolidated invoice OR splits selectively by Floor or Items.
/// </summary>
public sealed class SupermarketTokenService : ISupermarketTokenService
{
    private readonly TenantDbContext _db;
    private readonly ITransactionService _txService;
    private readonly IClock _clock;

    public SupermarketTokenService(TenantDbContext db, ITransactionService txService, IClock clock)
    {
        _db = db;
        _txService = txService;
        _clock = clock;
    }

    public async Task<ConsolidatedTokenViewDto> OpenOrGetTokenAsync(OpenTokenRequest request, CancellationToken ct = default)
    {
        var code = string.IsNullOrWhiteSpace(request.TokenCode)
            ? await GenerateTokenCodeAsync(request.BranchId, ct)
            : request.TokenCode.Trim().ToUpperInvariant();

        var existing = await _db.ShoppingTokens
            .Include(t => t.Lines)
            .FirstOrDefaultAsync(t => t.BranchId == request.BranchId && t.TokenCode == code, ct);

        if (existing is null)
        {
            existing = new ShoppingToken
            {
                BranchId = request.BranchId,
                TokenCode = code,
                CaptureMethod = request.CaptureMethod,
                CustomerId = request.CustomerId,
                CustomerName = request.CustomerName,
                CustomerPhone = request.CustomerPhone,
                RfidBasketCode = request.RfidBasketCode,
                Status = ShoppingTokenStatus.Open,
                BusinessDate = DateOnly.FromDateTime(_clock.UtcNow)
            };
            _db.ShoppingTokens.Add(existing);
            await _db.SaveChangesAsync(ct);
        }

        return await BuildConsolidatedViewAsync(existing, ct);
    }

    public async Task<ConsolidatedTokenViewDto> AddFloorItemsAsync(string tokenCode, AddTokenFloorItemsRequest request, CancellationToken ct = default)
    {
        var code = tokenCode.Trim().ToUpperInvariant();
        var token = await _db.ShoppingTokens
            .Include(t => t.Lines)
            .FirstOrDefaultAsync(t => t.BranchId == request.BranchId && t.TokenCode == code, ct)
            ?? throw new InvalidOperationException($"Shopping token '{code}' not found.");

        if (token.Status == ShoppingTokenStatus.Completed || token.Status == ShoppingTokenStatus.Cancelled)
            throw new InvalidOperationException($"Token '{code}' is already {token.Status}.");

        var itemIds = request.Items.Select(i => i.ItemId).Distinct().ToList();
        var items = await _db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);

        foreach (var line in request.Items)
        {
            if (line.Quantity <= 0m) continue;

            // Idempotency guard for offline-first floor sync / duplicate RFID reads
            if (!string.IsNullOrWhiteSpace(line.ClientCorrelationId) &&
                token.Lines.Any(l => l.ClientCorrelationId == line.ClientCorrelationId))
            {
                continue;
            }

            if (!items.TryGetValue(line.ItemId, out var masterItem))
                throw new InvalidOperationException($"Item '{line.ItemId}' not found.");

            var price = line.OverridePrice ?? masterItem.SalesRate;

            // Merge identical unbilled line on same floor + batch + variant if no explicit correlation ID
            var mergeTarget = string.IsNullOrWhiteSpace(line.ClientCorrelationId)
                ? token.Lines.FirstOrDefault(l =>
                    l.FloorCode == request.FloorCode &&
                    l.ItemId == line.ItemId &&
                    l.BatchNo == line.BatchNo &&
                    l.ColourId == line.ColourId &&
                    l.SizeId == line.SizeId &&
                    l.DesignId == line.DesignId &&
                    l.BilledQuantity == 0m)
                : null;

            if (mergeTarget is not null)
            {
                mergeTarget.Quantity += line.Quantity;
            }
            else
            {
                token.Lines.Add(new ShoppingTokenLine
                {
                    FloorCode = request.FloorCode.Trim().ToUpperInvariant(),
                    FloorName = request.FloorName.Trim(),
                    GodownId = request.GodownId,
                    CounterTerminalId = request.CounterTerminalId,
                    ItemId = line.ItemId,
                    ColourId = line.ColourId,
                    SizeId = line.SizeId,
                    DesignId = line.DesignId,
                    BatchNo = line.BatchNo,
                    Quantity = line.Quantity,
                    UnitPrice = price,
                    DiscountPercent = line.DiscountPercent,
                    ClientCorrelationId = line.ClientCorrelationId
                });
            }
        }

        await _db.SaveChangesAsync(ct);
        return await BuildConsolidatedViewAsync(token, ct);
    }

    public async Task<ConsolidatedTokenViewDto> GetConsolidatedAsync(long branchId, string tokenCode, CancellationToken ct = default)
    {
        var code = tokenCode.Trim().ToUpperInvariant();
        var token = await _db.ShoppingTokens
            .AsNoTracking()
            .Include(t => t.Lines)
            .FirstOrDefaultAsync(t => t.BranchId == branchId && t.TokenCode == code, ct)
            ?? throw new InvalidOperationException($"Shopping token '{code}' not found.");

        return await BuildConsolidatedViewAsync(token, ct);
    }

    public async Task<SalesInvoice> CheckoutMergeAllAsync(
        string tokenCode,
        TokenMergeCheckoutRequest request,
        long userId,
        CancellationToken ct = default)
    {
        var code = tokenCode.Trim().ToUpperInvariant();
        var token = await _db.ShoppingTokens
            .Include(t => t.Lines)
            .FirstOrDefaultAsync(t => t.BranchId == request.BranchId && t.TokenCode == code, ct)
            ?? throw new InvalidOperationException($"Shopping token '{code}' not found.");

        var remaining = token.Lines.Where(l => l.RemainingQuantity > 0m).ToList();
        if (remaining.Count == 0)
            throw new InvalidOperationException($"Token '{code}' has no unbilled items remaining.");

        var salesLines = remaining.Select(l => new SalesLineInput(
            l.ItemId, l.GodownId, l.BatchNo, l.RemainingQuantity, 0m, l.UnitPrice, l.DiscountPercent)).ToList();

        var invoice = await _txService.CreateSalesAsync(new CreateSalesRequest(
            request.BranchId,
            request.DocumentTypeId,
            request.FinancialYearId,
            null,
            false,
            DateOnly.FromDateTime(_clock.UtcNow),
            request.CustomerId,
            request.DefaultGodownId,
            null,
            request.PaymentMode,
            null,
            request.OtherCharges,
            request.RoundOff,
            false,
            request.Narration ?? $"Merged Supermarket Token {token.TokenCode} ({remaining.Select(r => r.FloorCode).Distinct().Count()} floors)",
            salesLines), userId, ct);

        foreach (var line in remaining)
        {
            line.BilledQuantity = line.Quantity;
            line.SalesInvoiceId = invoice.Id;
        }
        token.Status = ShoppingTokenStatus.Completed;
        await _db.SaveChangesAsync(ct);

        return invoice;
    }

    public async Task<IReadOnlyList<SalesInvoice>> CheckoutSplitAsync(
        string tokenCode,
        TokenSplitCheckoutRequest request,
        long userId,
        CancellationToken ct = default)
    {
        if (request.Splits.Count == 0)
            throw new InvalidOperationException("At least one split group is required.");

        var code = tokenCode.Trim().ToUpperInvariant();
        var token = await _db.ShoppingTokens
            .Include(t => t.Lines)
            .FirstOrDefaultAsync(t => t.BranchId == request.BranchId && t.TokenCode == code, ct)
            ?? throw new InvalidOperationException($"Shopping token '{code}' not found.");

        var createdInvoices = new List<SalesInvoice>(request.Splits.Count);

        foreach (var split in request.Splits)
        {
            var matchedAllocations = new List<(ShoppingTokenLine Line, decimal Qty)>();

            if (split.LineSelections is { Count: > 0 })
            {
                foreach (var sel in split.LineSelections)
                {
                    var line = token.Lines.FirstOrDefault(l => l.Id == sel.TokenLineId)
                        ?? throw new InvalidOperationException($"Token line '{sel.TokenLineId}' not found.");

                    if (sel.QuantityToBill <= 0m || sel.QuantityToBill > line.RemainingQuantity)
                        throw new InvalidOperationException($"Invalid split quantity for line '{sel.TokenLineId}'.");

                    matchedAllocations.Add((line, sel.QuantityToBill));
                }
            }
            else if (split.FloorCodes is { Count: > 0 })
            {
                var floorSet = split.FloorCodes.Select(f => f.Trim().ToUpperInvariant()).ToHashSet();
                foreach (var line in token.Lines.Where(l => floorSet.Contains(l.FloorCode) && l.RemainingQuantity > 0m))
                {
                    matchedAllocations.Add((line, line.RemainingQuantity));
                }
            }

            if (matchedAllocations.Count == 0)
                throw new InvalidOperationException($"Split group '{split.BillLabel}' has no billable items.");

            var salesLines = matchedAllocations.Select(a => new SalesLineInput(
                a.Line.ItemId, a.Line.GodownId, a.Line.BatchNo, a.Qty, 0m, a.Line.UnitPrice, a.Line.DiscountPercent)).ToList();

            var inv = await _txService.CreateSalesAsync(new CreateSalesRequest(
                request.BranchId,
                request.DocumentTypeId,
                request.FinancialYearId,
                null,
                false,
                DateOnly.FromDateTime(_clock.UtcNow),
                split.CustomerId,
                request.DefaultGodownId,
                null,
                split.PaymentMode,
                null,
                0m,
                0m,
                false,
                $"Split Bill ({split.BillLabel}) from Token {token.TokenCode}",
                salesLines), userId, ct);

            foreach (var (line, qty) in matchedAllocations)
            {
                line.BilledQuantity += qty;
                line.SalesInvoiceId = inv.Id;
            }

            createdInvoices.Add(inv);
        }

        var anyRemaining = token.Lines.Any(l => l.RemainingQuantity > 0m);
        token.Status = anyRemaining ? ShoppingTokenStatus.PartiallyBilled : ShoppingTokenStatus.Completed;
        await _db.SaveChangesAsync(ct);

        return createdInvoices;
    }

    private async Task<string> GenerateTokenCodeAsync(long branchId, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(_clock.UtcNow);
        var count = await _db.ShoppingTokens.CountAsync(t => t.BranchId == branchId && t.BusinessDate == today, ct);
        return $"TKN-{today:yyMMdd}-{(count + 1):D4}";
    }

    private async Task<ConsolidatedTokenViewDto> BuildConsolidatedViewAsync(ShoppingToken token, CancellationToken ct)
    {
        var itemIds = token.Lines.Select(l => l.ItemId).Distinct().ToList();
        var itemNames = await _db.Items.AsNoTracking()
            .Where(i => itemIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, i => i.Name, ct);

        var lineDtos = token.Lines.Select(l =>
        {
            var est = Math.Round(l.RemainingQuantity * l.UnitPrice * (1m - l.DiscountPercent / 100m), 2, MidpointRounding.AwayFromZero);
            return new TokenLineViewDto(
                l.Id, l.FloorCode, l.FloorName, l.GodownId, l.ItemId,
                itemNames.TryGetValue(l.ItemId, out var nm) ? nm : $"Item #{l.ItemId}",
                l.Quantity, l.BilledQuantity, l.RemainingQuantity, l.UnitPrice, l.DiscountPercent, est);
        }).ToList();

        var floorSummaries = lineDtos
            .GroupBy(l => new { l.FloorCode, l.FloorName })
            .OrderBy(g => g.Key.FloorCode)
            .Select(g => new TokenFloorSummaryDto(
                g.Key.FloorCode,
                g.Key.FloorName,
                g.Count(),
                g.Sum(x => x.RemainingQuantity),
                g.Sum(x => x.EstimatedLineAmount)))
            .ToList();

        return new ConsolidatedTokenViewDto(
            token.Id,
            token.TokenCode,
            token.CaptureMethod,
            token.Status,
            token.CustomerName,
            token.CustomerPhone,
            lineDtos.Sum(x => x.EstimatedLineAmount),
            floorSummaries,
            lineDtos);
    }
}
