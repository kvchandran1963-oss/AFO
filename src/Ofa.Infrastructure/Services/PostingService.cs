using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Domain.Entities.Tenant;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Services;

/// <summary>
/// Atomically maintains immutable ItemLedgerEntry/LedgerEntry logs alongside O(1) materialized
/// ItemStockBalance and LedgerBalance tables for high-speed queries at scale.
/// </summary>
public sealed class PostingService : IPostingService
{
    private readonly TenantDbContext _db;

    public PostingService(TenantDbContext db)
    {
        _db = db;
    }

    public async Task AdjustStockAsync(
        long branchId,
        long godownId,
        long financialYearId,
        long itemId,
        string batchNo,
        DateOnly? expiryDate,
        DateOnly txDate,
        string sourceType,
        long sourceDocumentId,
        string sourceDocumentNumber,
        decimal inQty,
        decimal outQty,
        decimal unitCost,
        CancellationToken ct = default)
    {
        var normalizedBatch = batchNo.Trim();
        _db.ItemLedgerEntries.Add(new ItemLedgerEntry
        {
            BranchId = branchId,
            GodownId = godownId,
            FinancialYearId = financialYearId,
            ItemId = itemId,
            BatchNo = normalizedBatch,
            TransactionDate = txDate,
            SourceType = sourceType,
            SourceDocumentId = sourceDocumentId,
            SourceDocumentNumber = sourceDocumentNumber,
            InQuantity = inQty,
            OutQuantity = outQty,
            UnitCost = unitCost
        });

        var balance = await _db.ItemStockBalances.FirstOrDefaultAsync(b =>
            b.BranchId == branchId &&
            b.GodownId == godownId &&
            b.ItemId == itemId &&
            b.BatchNo == normalizedBatch, ct);

        if (balance is null)
        {
            balance = new ItemStockBalance
            {
                BranchId = branchId,
                GodownId = godownId,
                ItemId = itemId,
                BatchNo = normalizedBatch,
                ExpiryDate = expiryDate,
                AvailableQuantity = inQty - outQty,
                AverageCost = unitCost
            };
            _db.ItemStockBalances.Add(balance);
        }
        else
        {
            if (inQty > 0m && unitCost > 0m && balance.AvailableQuantity + inQty > 0m)
            {
                var currentVal = Math.Max(0m, balance.AvailableQuantity) * balance.AverageCost;
                var incomingVal = inQty * unitCost;
                balance.AverageCost = Math.Round((currentVal + incomingVal) / (Math.Max(0m, balance.AvailableQuantity) + inQty), 4, MidpointRounding.AwayFromZero);
            }
            balance.AvailableQuantity += inQty - outQty;
            if (expiryDate.HasValue) balance.ExpiryDate = expiryDate;
        }

        await _db.SaveChangesAsync(ct);
    }

    public async Task PostLedgerEntriesAsync(
        long branchId,
        long financialYearId,
        DateOnly postingDate,
        string sourceType,
        long sourceDocumentId,
        string sourceDocumentNumber,
        string? narration,
        IReadOnlyList<(long LedgerId, long? CostCentreId, decimal Debit, decimal Credit)> entries,
        CancellationToken ct = default)
    {
        var nonZero = entries.Where(e => e.Debit > 0m || e.Credit > 0m).ToList();
        if (nonZero.Count == 0) return;

        var totalDr = nonZero.Sum(e => e.Debit);
        var totalCr = nonZero.Sum(e => e.Credit);
        if (Math.Round(totalDr, 2) != Math.Round(totalCr, 2))
            throw new InvalidOperationException($"Unbalanced accounting posting ({totalDr:0.00} Dr vs {totalCr:0.00} Cr).");

        foreach (var entry in nonZero)
        {
            _db.LedgerEntries.Add(new LedgerEntry
            {
                BranchId = branchId,
                FinancialYearId = financialYearId,
                LedgerId = entry.LedgerId,
                CostCentreId = entry.CostCentreId,
                PostingDate = postingDate,
                SourceType = sourceType,
                SourceDocumentId = sourceDocumentId,
                SourceDocumentNumber = sourceDocumentNumber,
                DebitAmount = entry.Debit,
                CreditAmount = entry.Credit,
                Narration = narration
            });

            var bal = await _db.LedgerBalances.FirstOrDefaultAsync(b =>
                b.BranchId == branchId &&
                b.FinancialYearId == financialYearId &&
                b.LedgerId == entry.LedgerId, ct);

            if (bal is null)
            {
                _db.LedgerBalances.Add(new LedgerBalance
                {
                    BranchId = branchId,
                    FinancialYearId = financialYearId,
                    LedgerId = entry.LedgerId,
                    TotalDebit = entry.Debit,
                    TotalCredit = entry.Credit
                });
            }
            else
            {
                bal.TotalDebit += entry.Debit;
                bal.TotalCredit += entry.Credit;
            }
        }

        await _db.SaveChangesAsync(ct);
    }
}
