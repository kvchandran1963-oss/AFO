using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Services;

public sealed class FinancialControlService : IFinancialControlService
{
    private readonly TenantDbContext _db;
    private readonly IPostingService _posting;
    private readonly IBatchStockService _batchStock;
    private readonly IDocumentNumberingService _numbering;
    private readonly IClock _clock;

    public FinancialControlService(
        TenantDbContext db,
        IPostingService posting,
        IBatchStockService batchStock,
        IDocumentNumberingService numbering,
        IClock clock)
    {
        _db = db;
        _posting = posting;
        _batchStock = batchStock;
        _numbering = numbering;
        _clock = clock;
    }

    public async Task<IReadOnlyList<FinancialYear>> GetFinancialYearsAsync(CancellationToken ct = default)
        => await _db.FinancialYears.AsNoTracking().OrderByDescending(f => f.StartDate).ToListAsync(ct);

    public async Task<(FinancialYear NewYear, FySyncResultDto? SyncResult)> TransitionFinancialYearAsync(
        StartFinancialYearTransitionRequest request,
        long userId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.NewCode))
            throw new InvalidOperationException("Financial Year code is required (e.g. 2027-28).");

        var code = request.NewCode.Trim();
        if (await _db.FinancialYears.AnyAsync(f => f.Code == code, ct))
            throw new InvalidOperationException($"Financial Year '{code}' already exists.");

        var currentFy = await _db.FinancialYears
            .OrderByDescending(f => f.IsCurrent)
            .ThenByDescending(f => f.EndDate)
            .FirstOrDefaultAsync(ct);

        if (request.SplitMode == FinancialYearSplitMode.ContinueWithoutSplit)
        {
            // Keep books continuous without splitting balances or closing prior year
            if (currentFy is not null)
            {
                currentFy.IsCurrent = false;
                currentFy.IsClosed = false;
            }

            var contFy = new FinancialYear
            {
                Code = code,
                StartDate = request.StartDate,
                EndDate = request.EndDate,
                IsCurrent = true,
                IsClosed = false,
                SplitMode = FinancialYearSplitMode.ContinueWithoutSplit,
                PreviousFinancialYearId = currentFy?.Id,
                OpeningSyncStatus = FyOpeningSyncStatus.NotRequired,
                InvoicePrefixCode = request.InvoicePrefixCode,
                CreatedByUserId = userId
            };
            _db.FinancialYears.Add(contFy);
            await UpsertCompanySettingBoolAsync("documents.resetNumbersPerFinancialYear", request.ResetDocumentNumbers ?? false, userId, ct);
            await _db.SaveChangesAsync(ct);
            return (contFy, null);
        }

        // SplitPerFinancialYear OR SplitByDate
        var cutoff = request.SplitMode == FinancialYearSplitMode.SplitByDate
            ? (request.CutoffDate ?? request.StartDate)
            : request.StartDate;

        if (currentFy is not null)
        {
            currentFy.IsCurrent = false;
            if (!request.DeferOpeningSync && request.LockPriorYear)
                currentFy.IsClosed = true;
        }

        var nextFy = new FinancialYear
        {
            Code = code,
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            CutoffDate = cutoff,
            IsCurrent = true,
            IsClosed = false,
            SplitMode = request.SplitMode,
            PreviousFinancialYearId = currentFy?.Id,
            OpeningSyncStatus = request.DeferOpeningSync
                ? FyOpeningSyncStatus.PendingSync
                : (!request.IncludeOpeningBalances && !request.IncludeOpeningStock
                    ? FyOpeningSyncStatus.SkippedBySetting
                    : FyOpeningSyncStatus.PendingSync),
            InvoicePrefixCode = string.IsNullOrWhiteSpace(request.InvoicePrefixCode) ? code : request.InvoicePrefixCode.Trim(),
            CreatedByUserId = userId
        };
        _db.FinancialYears.Add(nextFy);

        if (request.ResetDocumentNumbers.HasValue)
            await UpsertCompanySettingBoolAsync("documents.resetNumbersPerFinancialYear", request.ResetDocumentNumbers.Value, userId, ct);

        await _db.SaveChangesAsync(ct);

        if (request.DeferOpeningSync || (!request.IncludeOpeningBalances && !request.IncludeOpeningStock))
            return (nextFy, null);

        var syncResult = await SyncOpeningFromPreviousYearAsync(
            nextFy.Id,
            new SyncFyOpeningRequest(request.IncludeOpeningBalances, request.IncludeOpeningStock, request.LockPriorYear),
            userId,
            ct);

        return (nextFy, syncResult);
    }

    public async Task<FySyncResultDto> SyncOpeningFromPreviousYearAsync(
        long targetFinancialYearId,
        SyncFyOpeningRequest request,
        long userId,
        CancellationToken ct = default)
    {
        var targetFy = await _db.FinancialYears.FirstOrDefaultAsync(f => f.Id == targetFinancialYearId, ct)
            ?? throw new InvalidOperationException($"Target Financial Year #{targetFinancialYearId} not found.");

        var prevFy = targetFy.PreviousFinancialYearId.HasValue
            ? await _db.FinancialYears.FirstOrDefaultAsync(f => f.Id == targetFy.PreviousFinancialYearId.Value, ct)
            : await _db.FinancialYears.Where(f => f.Id != targetFy.Id && f.StartDate < targetFy.StartDate)
                .OrderByDescending(f => f.EndDate).FirstOrDefaultAsync(ct);

        var cutoffEnd = targetFy.CutoffDate.HasValue
            ? targetFy.CutoffDate.Value.AddDays(-1)
            : (prevFy?.EndDate ?? targetFy.StartDate.AddDays(-1));

        var now = _clock.UtcNow;
        var ledgersSynced = 0;
        var stockBatchesSynced = 0;
        decimal netProfitTransferred = 0m;
        decimal totalStockValue = 0m;

        // 1. Sync Opening Ledger Balances (Assets / Liabilities / Equity + Net P&L) if enabled
        if (request.IncludeOpeningBalances)
        {
            var groups = await _db.LedgerGroups.AsNoTracking().ToDictionaryAsync(g => g.Id, ct);
            var ledgers = await _db.Ledgers.Include(l => l.LedgerGroup).ToListAsync(ct);

            var entriesUpToCutoff = await _db.LedgerEntries.AsNoTracking()
                .Where(e => e.PostingDate <= cutoffEnd)
                .GroupBy(e => e.LedgerId)
                .Select(g => new { LedgerId = g.Key, Dr = g.Sum(x => x.DebitAmount), Cr = g.Sum(x => x.CreditAmount) })
                .ToDictionaryAsync(x => x.LedgerId, ct);

            // Compute Net Profit / Loss from Income & Expense ledgers up to cutoff
            decimal totalIncome = 0m, totalExpense = 0m;
            foreach (var l in ledgers)
            {
                var nature = l.LedgerGroup?.Nature ?? AccountNature.Assets;
                if (nature is not (AccountNature.Income or AccountNature.Expense)) continue;

                entriesUpToCutoff.TryGetValue(l.Id, out var txSum);
                var openSigned = string.Equals(l.OpeningBalanceType, "Cr", StringComparison.OrdinalIgnoreCase)
                    ? -l.OpeningBalance
                    : l.OpeningBalance;
                var closeSigned = openSigned + (txSum?.Dr ?? 0m) - (txSum?.Cr ?? 0m);

                if (nature == AccountNature.Income) totalIncome += -closeSigned;
                else totalExpense += closeSigned;
            }
            netProfitTransferred = Math.Round(totalIncome - totalExpense, 2, MidpointRounding.AwayFromZero);

            // Replace non-manual snapshots idempotently so Delayed Sync can be run safely after late audit vouchers
            var existingSnapshots = await _db.FyOpeningBalanceSnapshots
                .Where(s => s.FinancialYearId == targetFy.Id && !s.IsManualOverride)
                .ToListAsync(ct);
            _db.FyOpeningBalanceSnapshots.RemoveRange(existingSnapshots);

            foreach (var l in ledgers)
            {
                var nature = l.LedgerGroup?.Nature ?? AccountNature.Assets;
                if (nature is AccountNature.Income or AccountNature.Expense)
                {
                    l.OpeningBalance = 0m;
                    l.OpeningBalanceType = nature == AccountNature.Income ? "Cr" : "Dr";
                    continue;
                }

                entriesUpToCutoff.TryGetValue(l.Id, out var txSum);
                var openSigned = string.Equals(l.OpeningBalanceType, "Cr", StringComparison.OrdinalIgnoreCase)
                    ? -l.OpeningBalance
                    : l.OpeningBalance;
                var closeSigned = openSigned + (txSum?.Dr ?? 0m) - (txSum?.Cr ?? 0m);

                if (l.Code is "CAPITAL" or "RETAINED_EARNINGS")
                {
                    // Capital/Equity ledger absorbs Net Profit/Loss if present; prefer RETAINED_EARNINGS if both exist
                    if (l.Code == "RETAINED_EARNINGS" || !ledgers.Any(x => x.Code == "RETAINED_EARNINGS"))
                    {
                        closeSigned -= netProfitTransferred; // Cr is negative signed
                    }
                }

                var absBal = Math.Round(Math.Abs(closeSigned), 2, MidpointRounding.AwayFromZero);
                var balType = closeSigned >= 0m ? "Dr" : "Cr";
                l.OpeningBalance = absBal;
                l.OpeningBalanceType = balType;

                if (absBal > 0m)
                {
                    _db.FyOpeningBalanceSnapshots.Add(new FyOpeningBalanceSnapshot
                    {
                        FinancialYearId = targetFy.Id,
                        LedgerId = l.Id,
                        OpeningDebit = balType == "Dr" ? absBal : 0m,
                        OpeningCredit = balType == "Cr" ? absBal : 0m,
                        SyncedAtUtc = now,
                        CreatedByUserId = userId
                    });
                    ledgersSynced++;
                }
            }
        }

        // 2. Sync Opening Stock Snapshot (Batch & Godown) if enabled
        if (request.IncludeOpeningStock)
        {
            var oldStockSnaps = await _db.FyOpeningStockSnapshots
                .Where(s => s.FinancialYearId == targetFy.Id)
                .ToListAsync(ct);
            _db.FyOpeningStockSnapshots.RemoveRange(oldStockSnaps);

            var balances = await _db.ItemStockBalances.AsNoTracking()
                .Where(b => b.AvailableQuantity != 0m)
                .ToListAsync(ct);

            foreach (var b in balances)
            {
                var val = Math.Round(b.AvailableQuantity * b.AverageCost, 2, MidpointRounding.AwayFromZero);
                totalStockValue += val;
                _db.FyOpeningStockSnapshots.Add(new FyOpeningStockSnapshot
                {
                    FinancialYearId = targetFy.Id,
                    BranchId = b.BranchId,
                    GodownId = b.GodownId,
                    ItemId = b.ItemId,
                    BatchNo = b.BatchNo,
                    ExpiryDate = b.ExpiryDate,
                    OpeningQuantity = b.AvailableQuantity,
                    UnitCost = b.AverageCost,
                    TotalValue = val,
                    SyncedAtUtc = now,
                    CreatedByUserId = userId
                });
                stockBatchesSynced++;
            }
        }

        targetFy.OpeningSyncStatus = (!request.IncludeOpeningBalances && !request.IncludeOpeningStock)
            ? FyOpeningSyncStatus.SkippedBySetting
            : FyOpeningSyncStatus.Synced;
        targetFy.LastOpeningSyncAtUtc = now;
        targetFy.NetProfitTransferred = netProfitTransferred;

        if (request.LockPriorYear && prevFy is not null)
            prevFy.IsClosed = true;

        await _db.SaveChangesAsync(ct);

        return new FySyncResultDto(
            targetFy.Id,
            targetFy.Code,
            targetFy.OpeningSyncStatus,
            ledgersSynced,
            stockBatchesSynced,
            netProfitTransferred,
            Math.Round(totalStockValue, 2, MidpointRounding.AwayFromZero),
            now);
    }

    // ============================================================
    // CHEQUE REGISTER (Pending -> Cleared / Bounced with Auto Voucher)
    // ============================================================
    public async Task<IReadOnlyList<ChequeRegisterEntry>> GetChequesAsync(long? branchId, ChequeStatus? status, CancellationToken ct = default)
    {
        var q = _db.ChequeRegisterEntries.AsNoTracking().AsQueryable();
        if (branchId.HasValue) q = q.Where(c => c.BranchId == branchId.Value);
        if (status.HasValue) q = q.Where(c => c.Status == status.Value);
        return await q.OrderByDescending(c => c.ChequeDate).ThenByDescending(c => c.Id).ToListAsync(ct);
    }

    public async Task<ChequeRegisterEntry> RecordChequeAsync(RecordChequeRequest request, long userId, CancellationToken ct = default)
    {
        if (request.Amount <= 0m) throw new InvalidOperationException("Cheque amount must be greater than zero.");
        if (string.IsNullOrWhiteSpace(request.ChequeNumber)) throw new InvalidOperationException("Cheque number is required.");

        var entry = new ChequeRegisterEntry
        {
            BranchId = request.BranchId,
            FinancialYearId = request.FinancialYearId,
            Direction = request.Direction,
            ChequeNumber = request.ChequeNumber.Trim(),
            ChequeDate = request.ChequeDate,
            DrawerBankName = request.DrawerBankName?.Trim(),
            BankLedgerId = request.BankLedgerId,
            PartyLedgerId = request.PartyLedgerId,
            Amount = Math.Round(request.Amount, 2, MidpointRounding.AwayFromZero),
            Status = ChequeStatus.Pending,
            Remarks = request.Remarks,
            CreatedByUserId = userId
        };
        _db.ChequeRegisterEntries.Add(entry);
        await _db.SaveChangesAsync(ct);
        return entry;
    }

    public async Task<ChequeRegisterEntry> ClearChequeAsync(long chequeId, DateOnly clearedDate, long voucherDocTypeId, long userId, CancellationToken ct = default)
    {
        var entry = await _db.ChequeRegisterEntries.FirstOrDefaultAsync(c => c.Id == chequeId, ct)
            ?? throw new InvalidOperationException("Cheque entry not found.");
        if (entry.Status != ChequeStatus.Pending)
            throw new InvalidOperationException($"Cheque '{entry.ChequeNumber}' is already {entry.Status}.");

        var doc = await _numbering.IssueNextNumberAsync(voucherDocTypeId, entry.BranchId, entry.FinancialYearId, ct);
        var voucher = new Voucher
        {
            BranchId = entry.BranchId,
            DocumentTypeId = voucherDocTypeId,
            FinancialYearId = entry.FinancialYearId,
            VoucherType = entry.Direction == ChequeDirection.Received ? VoucherType.Receipt : VoucherType.Payment,
            VoucherNumber = doc.FormattedNumber,
            VoucherDate = clearedDate,
            TotalAmount = entry.Amount,
            ChequeNumber = entry.ChequeNumber,
            ChequeDate = entry.ChequeDate,
            Narration = $"Cheque Cleared: {entry.ChequeNumber}",
            IsPosted = true,
            CreatedByUserId = userId
        };

        var lines = entry.Direction == ChequeDirection.Received
            ? new List<(long, long?, decimal, decimal)> { (entry.BankLedgerId, null, entry.Amount, 0m), (entry.PartyLedgerId, null, 0m, entry.Amount) }
            : new List<(long, long?, decimal, decimal)> { (entry.PartyLedgerId, null, entry.Amount, 0m), (entry.BankLedgerId, null, 0m, entry.Amount) };

        foreach (var (ledId, ccId, dr, cr) in lines)
            voucher.Lines.Add(new VoucherLine { LedgerId = ledId, CostCentreId = ccId, DebitAmount = dr, CreditAmount = cr });

        _db.Vouchers.Add(voucher);
        await _db.SaveChangesAsync(ct);

        await _posting.PostLedgerEntriesAsync(
            entry.BranchId, entry.FinancialYearId, clearedDate,
            "ChequeClear", entry.Id, voucher.VoucherNumber, voucher.Narration, lines, ct);

        entry.Status = ChequeStatus.Cleared;
        entry.ClearedOrBouncedDate = clearedDate;
        entry.VoucherId = voucher.Id;
        await _db.SaveChangesAsync(ct);
        return entry;
    }

    public async Task<ChequeRegisterEntry> BounceChequeAsync(long chequeId, DateOnly bouncedDate, long voucherDocTypeId, string? remarks, long userId, CancellationToken ct = default)
    {
        var entry = await _db.ChequeRegisterEntries.FirstOrDefaultAsync(c => c.Id == chequeId, ct)
            ?? throw new InvalidOperationException("Cheque entry not found.");

        if (entry.Status == ChequeStatus.Bounced)
            throw new InvalidOperationException("Cheque is already marked Bounced.");

        // If it had already been cleared & posted, automatically post a reverse Journal entry
        if (entry.Status == ChequeStatus.Cleared)
        {
            var doc = await _numbering.IssueNextNumberAsync(voucherDocTypeId, entry.BranchId, entry.FinancialYearId, ct);
            var rev = new Voucher
            {
                BranchId = entry.BranchId,
                DocumentTypeId = voucherDocTypeId,
                FinancialYearId = entry.FinancialYearId,
                VoucherType = VoucherType.Journal,
                VoucherNumber = doc.FormattedNumber,
                VoucherDate = bouncedDate,
                TotalAmount = entry.Amount,
                ChequeNumber = entry.ChequeNumber,
                Narration = $"Cheque Bounced Reversal ({entry.ChequeNumber}): {remarks}",
                IsPosted = true,
                CreatedByUserId = userId
            };
            var lines = entry.Direction == ChequeDirection.Received
                ? new List<(long, long?, decimal, decimal)> { (entry.PartyLedgerId, null, entry.Amount, 0m), (entry.BankLedgerId, null, 0m, entry.Amount) }
                : new List<(long, long?, decimal, decimal)> { (entry.BankLedgerId, null, entry.Amount, 0m), (entry.PartyLedgerId, null, 0m, entry.Amount) };

            foreach (var (ledId, ccId, dr, cr) in lines)
                rev.Lines.Add(new VoucherLine { LedgerId = ledId, CostCentreId = ccId, DebitAmount = dr, CreditAmount = cr });

            _db.Vouchers.Add(rev);
            await _db.SaveChangesAsync(ct);
            await _posting.PostLedgerEntriesAsync(entry.BranchId, entry.FinancialYearId, bouncedDate, "ChequeBounce", entry.Id, rev.VoucherNumber, rev.Narration, lines, ct);
            entry.ReversalVoucherId = rev.Id;
        }

        entry.Status = ChequeStatus.Bounced;
        entry.ClearedOrBouncedDate = bouncedDate;
        if (!string.IsNullOrWhiteSpace(remarks)) entry.Remarks = remarks;
        await _db.SaveChangesAsync(ct);
        return entry;
    }

    // ============================================================
    // STOCK JOURNAL / PHYSICAL STOCK / DAMAGE WRITE-OFF
    // ============================================================
    public async Task<IReadOnlyList<StockAdjustment>> GetStockAdjustmentsAsync(long? branchId, CancellationToken ct = default)
    {
        var q = _db.StockAdjustments.AsNoTracking().Include(a => a.Lines).AsQueryable();
        if (branchId.HasValue) q = q.Where(a => a.BranchId == branchId.Value);
        return await q.OrderByDescending(a => a.AdjustmentDate).ThenByDescending(a => a.Id).ToListAsync(ct);
    }

    public async Task<StockAdjustment> PostStockAdjustmentAsync(CreateStockAdjustmentRequest request, long userId, CancellationToken ct = default)
    {
        if (request.Lines.Count == 0) throw new InvalidOperationException("At least one item line is required.");

        var itemIds = request.Lines.Select(l => l.ItemId).Distinct().ToList();
        var items = await _db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
        var balances = await _db.ItemStockBalances.AsNoTracking()
            .Where(b => b.BranchId == request.BranchId && b.GodownId == request.GodownId && itemIds.Contains(b.ItemId))
            .ToListAsync(ct);

        var issued = await _numbering.IssueNextNumberAsync(request.DocumentTypeId, request.BranchId, request.FinancialYearId, ct);
        var adj = new StockAdjustment
        {
            BranchId = request.BranchId,
            DocumentTypeId = request.DocumentTypeId,
            FinancialYearId = request.FinancialYearId,
            AdjustmentNumber = issued.FormattedNumber,
            AdjustmentDate = request.AdjustmentDate,
            GodownId = request.GodownId,
            Kind = request.Kind,
            Remarks = request.Remarks,
            IsPosted = true,
            CreatedByUserId = userId
        };

        foreach (var l in request.Lines)
        {
            if (!items.TryGetValue(l.ItemId, out var item))
                throw new InvalidOperationException($"Item #{l.ItemId} not found.");

            var sysQty = balances
                .Where(b => b.ItemId == l.ItemId && (string.IsNullOrWhiteSpace(l.BatchNo) || b.BatchNo == l.BatchNo))
                .Sum(b => b.AvailableQuantity);

            var unitCost = l.OverrideUnitCost ?? (item.LandingCost > 0m ? item.LandingCost : item.PurchaseRate);
            var variance = request.Kind switch
            {
                StockAdjustmentKind.PhysicalStock => l.CountedOrDeltaQuantity - sysQty,
                StockAdjustmentKind.StockIncrease => Math.Abs(l.CountedOrDeltaQuantity),
                StockAdjustmentKind.StockDecrease or StockAdjustmentKind.DamageWriteOff => -Math.Abs(l.CountedOrDeltaQuantity),
                _ => 0m
            };

            var val = Math.Round(Math.Abs(variance) * unitCost, 2, MidpointRounding.AwayFromZero);
            adj.Lines.Add(new StockAdjustmentLine
            {
                ItemId = l.ItemId,
                BatchNo = l.BatchNo,
                SystemQuantity = sysQty,
                CountedOrDeltaQuantity = l.CountedOrDeltaQuantity,
                VarianceQuantity = variance,
                UnitCost = unitCost,
                VarianceValue = val
            });
            adj.TotalValue += val;
        }

        _db.StockAdjustments.Add(adj);
        await _db.SaveChangesAsync(ct);

        var sourceType = request.Kind.ToString();
        foreach (var line in adj.Lines)
        {
            if (line.VarianceQuantity > 0m)
            {
                await _batchStock.RecordInwardAsync(
                    adj.BranchId, adj.GodownId, adj.FinancialYearId, line.ItemId,
                    line.BatchNo, null, null, adj.AdjustmentDate,
                    sourceType, adj.Id, adj.AdjustmentNumber,
                    line.VarianceQuantity, line.UnitCost, ct: ct);
            }
            else if (line.VarianceQuantity < 0m)
            {
                await _batchStock.AllocateOutwardAsync(
                    adj.BranchId, adj.GodownId, adj.FinancialYearId, line.ItemId,
                    line.BatchNo, adj.AdjustmentDate,
                    sourceType, adj.Id, adj.AdjustmentNumber,
                    Math.Abs(line.VarianceQuantity), line.UnitCost,
                    BatchConsumptionStrategy.UnbatchedFirstThenFefo, true, ct);
            }
        }

        await _db.SaveChangesAsync(ct);
        return adj;
    }

    private async Task UpsertCompanySettingBoolAsync(string key, bool val, long userId, CancellationToken ct)
    {
        var row = await _db.SettingEntries.FirstOrDefaultAsync(s => s.Key == key && s.Scope == SettingScope.Company, ct);
        var json = val ? "true" : "false";
        if (row is null)
        {
            _db.SettingEntries.Add(new SettingEntry { Key = key, Scope = SettingScope.Company, ValueJson = json, CreatedByUserId = userId });
        }
        else
        {
            row.ValueJson = json;
            row.RowVersion += 1;
            row.UpdatedByUserId = userId;
        }
    }
}
