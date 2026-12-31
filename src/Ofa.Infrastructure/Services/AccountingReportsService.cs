using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Domain.Entities.Tenant;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Services;

/// <summary>
/// High-speed, mathematically verified Trial Balance, Multi-Level Trading &amp; P&amp;L,
/// Hierarchical Balance Sheet with Ratios, Closing Stock Valuation, and Ledger Statements.
/// </summary>
public sealed class AccountingReportsService : IAccountingReportsService
{
    private readonly TenantDbContext _db;

    public AccountingReportsService(TenantDbContext db)
    {
        _db = db;
    }

    public async Task<TrialBalanceReportDto> GetTrialBalanceAsync(
        long? branchId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default)
    {
        var groups = await _db.LedgerGroups.AsNoTracking().ToDictionaryAsync(g => g.Id, ct);

        var ledgersQuery = _db.Ledgers.AsNoTracking().Where(l => l.IsActive);
        if (branchId.HasValue)
            ledgersQuery = ledgersQuery.Where(l => l.BranchId == null || l.BranchId == branchId.Value);

        var ledgers = await ledgersQuery.OrderBy(l => l.Name).ToListAsync(ct);

        var entriesQuery = _db.LedgerEntries.AsNoTracking().Where(e => e.PostingDate <= toDate);
        if (branchId.HasValue)
            entriesQuery = entriesQuery.Where(e => e.BranchId == branchId.Value);

        var prePeriodAgg = await entriesQuery
            .Where(e => e.PostingDate < fromDate)
            .GroupBy(e => e.LedgerId)
            .Select(g => new { LedgerId = g.Key, Dr = g.Sum(x => x.DebitAmount), Cr = g.Sum(x => x.CreditAmount) })
            .ToDictionaryAsync(x => x.LedgerId, ct);

        var periodAgg = await entriesQuery
            .Where(e => e.PostingDate >= fromDate && e.PostingDate <= toDate)
            .GroupBy(e => e.LedgerId)
            .Select(g => new { LedgerId = g.Key, Dr = g.Sum(x => x.DebitAmount), Cr = g.Sum(x => x.CreditAmount) })
            .ToDictionaryAsync(x => x.LedgerId, ct);

        var rows = new List<TrialBalanceRowDto>(ledgers.Count);
        decimal totOpenDr = 0m, totOpenCr = 0m;
        decimal totPerDr = 0m, totPerCr = 0m;
        decimal totCloseDr = 0m, totCloseCr = 0m;

        foreach (var l in ledgers)
        {
            var masterOpenNet = l.OpeningBalanceType == "Cr" ? -l.OpeningBalance : l.OpeningBalance;
            var pre = prePeriodAgg.TryGetValue(l.Id, out var p) ? (p.Dr - p.Cr) : 0m;
            var netOpening = Math.Round(masterOpenNet + pre, 2, MidpointRounding.AwayFromZero);

            var openDr = netOpening > 0m ? netOpening : 0m;
            var openCr = netOpening < 0m ? Math.Abs(netOpening) : 0m;

            var perDr = periodAgg.TryGetValue(l.Id, out var cur) ? Math.Round(cur.Dr, 2, MidpointRounding.AwayFromZero) : 0m;
            var perCr = periodAgg.TryGetValue(l.Id, out cur) ? Math.Round(cur.Cr, 2, MidpointRounding.AwayFromZero) : 0m;

            var netClosing = Math.Round(netOpening + perDr - perCr, 2, MidpointRounding.AwayFromZero);
            var closeDr = netClosing > 0m ? netClosing : 0m;
            var closeCr = netClosing < 0m ? Math.Abs(netClosing) : 0m;

            if (openDr == 0m && openCr == 0m && perDr == 0m && perCr == 0m && closeDr == 0m && closeCr == 0m)
                continue;

            var grp = groups.TryGetValue(l.LedgerGroupId, out var g) ? g : null;
            rows.Add(new TrialBalanceRowDto(
                l.Id,
                l.Code,
                l.Name,
                l.LedgerGroupId,
                grp?.Name ?? "General",
                grp?.Nature ?? AccountNature.Assets,
                openDr,
                openCr,
                perDr,
                perCr,
                closeDr,
                closeCr));

            totOpenDr += openDr;
            totOpenCr += openCr;
            totPerDr += perDr;
            totPerCr += perCr;
            totCloseDr += closeDr;
            totCloseCr += closeCr;
        }

        var openingDiff = Math.Round(totOpenDr - totOpenCr, 2, MidpointRounding.AwayFromZero);
        var isBalanced = Math.Round(totCloseDr, 2) == Math.Round(totCloseCr, 2);

        return new TrialBalanceReportDto(
            branchId, fromDate, toDate,
            totOpenDr, totOpenCr, totPerDr, totPerCr, totCloseDr, totCloseCr,
            openingDiff, isBalanced, rows);
    }

    public async Task<ProfitAndLossReportDto> GetProfitAndLossAsync(
        long? branchId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default)
    {
        var allGroups = await _db.LedgerGroups.AsNoTracking().OrderBy(g => g.SortOrder).ThenBy(g => g.Name).ToListAsync(ct);
        var tb = await GetTrialBalanceAsync(branchId, fromDate, toDate, ct);

        var openingStock = await ComputeStockValuationAsync(branchId, fromDate.AddDays(-1), ct);
        var closingStock = await ComputeStockValuationAsync(branchId, toDate, ct);

        var directIncTree = BuildGroupTree(allGroups, tb.Rows, AccountNature.Income, affectsGrossProfitFilter: true, isCreditPositive: true);
        var directExpTree = BuildGroupTree(allGroups, tb.Rows, AccountNature.Expense, affectsGrossProfitFilter: true, isCreditPositive: false);
        var indirectIncTree = BuildGroupTree(allGroups, tb.Rows, AccountNature.Income, affectsGrossProfitFilter: false, isCreditPositive: true);
        var indirectExpTree = BuildGroupTree(allGroups, tb.Rows, AccountNature.Expense, affectsGrossProfitFilter: false, isCreditPositive: false);

        var directIncomeTotal = Math.Round(directIncTree.Sum(n => n.RolledUpAmount), 2, MidpointRounding.AwayFromZero);
        var directExpenseTotal = Math.Round(directExpTree.Sum(n => n.RolledUpAmount), 2, MidpointRounding.AwayFromZero);

        var tradingCredit = directIncomeTotal + closingStock;
        var tradingDebit = directExpenseTotal + openingStock;
        var grossDiff = Math.Round(tradingCredit - tradingDebit, 2, MidpointRounding.AwayFromZero);
        var grossProfit = grossDiff >= 0m ? grossDiff : 0m;
        var grossLoss = grossDiff < 0m ? Math.Abs(grossDiff) : 0m;
        var grossMarginPct = directIncomeTotal > 0m ? Math.Round((grossDiff / directIncomeTotal) * 100m, 2, MidpointRounding.AwayFromZero) : 0m;

        var indirectIncomeTotal = Math.Round(indirectIncTree.Sum(n => n.RolledUpAmount), 2, MidpointRounding.AwayFromZero);
        var indirectExpenseTotal = Math.Round(indirectExpTree.Sum(n => n.RolledUpAmount), 2, MidpointRounding.AwayFromZero);

        var netDiff = Math.Round(grossDiff + indirectIncomeTotal - indirectExpenseTotal, 2, MidpointRounding.AwayFromZero);
        var netProfit = netDiff >= 0m ? netDiff : 0m;
        var netLoss = netDiff < 0m ? Math.Abs(netDiff) : 0m;
        var totalRevenue = directIncomeTotal + indirectIncomeTotal;
        var netMarginPct = totalRevenue > 0m ? Math.Round((netDiff / totalRevenue) * 100m, 2, MidpointRounding.AwayFromZero) : 0m;

        return new ProfitAndLossReportDto(
            branchId,
            fromDate,
            toDate,
            openingStock,
            closingStock,
            directIncomeTotal,
            directExpenseTotal,
            grossProfit,
            grossLoss,
            grossMarginPct,
            indirectIncomeTotal,
            indirectExpenseTotal,
            netProfit,
            netLoss,
            netMarginPct,
            directIncTree,
            directExpTree,
            indirectIncTree,
            indirectExpTree);
    }

    public async Task<BalanceSheetReportDto> GetBalanceSheetAsync(
        long? branchId,
        long financialYearId,
        DateOnly asOfDate,
        CancellationToken ct = default)
    {
        var fy = await _db.FinancialYears.AsNoTracking().FirstOrDefaultAsync(f => f.Id == financialYearId, ct);
        var fyStart = fy?.StartDate ?? new DateOnly(asOfDate.Year, 4, 1);

        var allGroups = await _db.LedgerGroups.AsNoTracking().OrderBy(g => g.SortOrder).ThenBy(g => g.Name).ToListAsync(ct);
        var tb = await GetTrialBalanceAsync(branchId, fyStart, asOfDate, ct);
        var pl = await GetProfitAndLossAsync(branchId, fyStart, asOfDate, ct);

        var assetTree = BuildGroupTree(allGroups, tb.Rows, AccountNature.Assets, affectsGrossProfitFilter: null, isCreditPositive: false);

        // Combine Equity + Liabilities cleanly in the Liability & Equity tree (Schedule-III / Modern IFRS ready)
        var equityTree = BuildGroupTree(allGroups, tb.Rows, AccountNature.Equity, affectsGrossProfitFilter: null, isCreditPositive: true);
        var liabilityTree = BuildGroupTree(allGroups, tb.Rows, AccountNature.Liabilities, affectsGrossProfitFilter: null, isCreditPositive: true);
        var combinedRightTree = equityTree.Concat(liabilityTree).ToList();

        var netProfitOrLoss = pl.NetProfit > 0m ? pl.NetProfit : -pl.NetLoss;
        var totalAssets = Math.Round(assetTree.Sum(n => n.RolledUpAmount) + pl.ClosingStockValue, 2, MidpointRounding.AwayFromZero);

        var totalLiabilitiesAndEquity = Math.Round(
            combinedRightTree.Sum(n => n.RolledUpAmount) + netProfitOrLoss + pl.OpeningStockValue + tb.OpeningDifference,
            2,
            MidpointRounding.AwayFromZero);

        var difference = Math.Round(totalAssets - totalLiabilitiesAndEquity, 2, MidpointRounding.AwayFromZero);

        // Financial Ratios
        var currentAssets = assetTree
            .Where(n => n.GroupCode == "CUR_ASSETS" || n.GroupName.Contains("Current", StringComparison.OrdinalIgnoreCase))
            .Sum(n => n.RolledUpAmount) + pl.ClosingStockValue;
        var currentLiabilities = liabilityTree
            .Where(n => n.GroupCode == "CUR_LIAB" || n.GroupName.Contains("Current", StringComparison.OrdinalIgnoreCase))
            .Sum(n => n.RolledUpAmount);

        var workingCapital = Math.Round(currentAssets - currentLiabilities, 2, MidpointRounding.AwayFromZero);
        decimal? currentRatio = currentLiabilities > 0m
            ? Math.Round(currentAssets / currentLiabilities, 2, MidpointRounding.AwayFromZero)
            : null;

        return new BalanceSheetReportDto(
            branchId,
            asOfDate,
            pl.ClosingStockValue,
            netProfitOrLoss,
            tb.OpeningDifference,
            totalAssets,
            totalLiabilitiesAndEquity,
            difference,
            difference == 0m,
            workingCapital,
            currentRatio,
            assetTree,
            combinedRightTree);
    }

    public async Task<LedgerStatementDto> GetLedgerStatementAsync(
        long ledgerId,
        long? branchId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default)
    {
        var ledger = await _db.Ledgers.AsNoTracking().FirstOrDefaultAsync(l => l.Id == ledgerId, ct)
            ?? throw new InvalidOperationException("Ledger not found.");

        var entriesQuery = _db.LedgerEntries.AsNoTracking().Where(e => e.LedgerId == ledgerId);
        if (branchId.HasValue)
            entriesQuery = entriesQuery.Where(e => e.BranchId == branchId.Value);

        var pre = await entriesQuery
            .Where(e => e.PostingDate < fromDate)
            .GroupBy(_ => 1)
            .Select(g => new { Dr = g.Sum(x => x.DebitAmount), Cr = g.Sum(x => x.CreditAmount) })
            .FirstOrDefaultAsync(ct);

        var masterOpenNet = ledger.OpeningBalanceType == "Cr" ? -ledger.OpeningBalance : ledger.OpeningBalance;
        var running = Math.Round(masterOpenNet + (pre?.Dr ?? 0m) - (pre?.Cr ?? 0m), 2, MidpointRounding.AwayFromZero);
        var openAbs = Math.Abs(running);
        var openType = running >= 0m ? "Dr" : "Cr";

        var periodRows = await entriesQuery
            .Where(e => e.PostingDate >= fromDate && e.PostingDate <= toDate)
            .OrderBy(e => e.PostingDate)
            .ThenBy(e => e.Id)
            .ToListAsync(ct);

        var statementLines = new List<LedgerStatementLineDto>(periodRows.Count);
        foreach (var row in periodRows)
        {
            running = Math.Round(running + row.DebitAmount - row.CreditAmount, 2, MidpointRounding.AwayFromZero);
            statementLines.Add(new LedgerStatementLineDto(
                row.PostingDate,
                row.SourceType,
                row.SourceDocumentNumber,
                row.Narration,
                row.DebitAmount,
                row.CreditAmount,
                Math.Abs(running),
                running >= 0m ? "Dr" : "Cr"));
        }

        return new LedgerStatementDto(
            ledger.Id,
            ledger.Code,
            ledger.Name,
            openAbs,
            openType,
            Math.Abs(running),
            running >= 0m ? "Dr" : "Cr",
            statementLines);
    }

    private static List<AccountGroupTreeNodeDto> BuildGroupTree(
        IReadOnlyList<LedgerGroup> allGroups,
        IReadOnlyList<TrialBalanceRowDto> tbRows,
        AccountNature nature,
        bool? affectsGrossProfitFilter,
        bool isCreditPositive)
    {
        var matchingGroups = allGroups
            .Where(g => g.Nature == nature && (affectsGrossProfitFilter == null || g.AffectsGrossProfit == affectsGrossProfitFilter.Value))
            .ToList();

        var groupIds = matchingGroups.Select(g => g.Id).ToHashSet();
        var ledgersByGroup = tbRows
            .Where(r => groupIds.Contains(r.LedgerGroupId))
            .GroupBy(r => r.LedgerGroupId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<ProfitAndLossLedgerRowDto>)g.Select(x => new ProfitAndLossLedgerRowDto(
                    x.LedgerId,
                    x.LedgerCode,
                    x.LedgerName,
                    Math.Round(isCreditPositive ? (x.ClosingCredit - x.ClosingDebit) : (x.ClosingDebit - x.ClosingCredit), 2, MidpointRounding.AwayFromZero)))
                .ToList());

        var childrenMap = matchingGroups
            .Where(g => g.ParentGroupId.HasValue && groupIds.Contains(g.ParentGroupId.Value))
            .GroupBy(g => g.ParentGroupId!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());

        AccountGroupTreeNodeDto BuildNode(LedgerGroup g, int depth)
        {
            var directLedgers = ledgersByGroup.TryGetValue(g.Id, out var list) ? list : [];
            var directAmount = Math.Round(directLedgers.Sum(l => l.Amount), 2, MidpointRounding.AwayFromZero);

            var childGroups = childrenMap.TryGetValue(g.Id, out var kids) ? kids : [];
            var childNodes = childGroups
                .Select(k => BuildNode(k, depth + 1))
                .Where(n => n.RolledUpAmount != 0m || n.Ledgers.Count > 0 || n.Children.Count > 0)
                .ToList();

            var rolledUp = Math.Round(directAmount + childNodes.Sum(c => c.RolledUpAmount), 2, MidpointRounding.AwayFromZero);
            return new AccountGroupTreeNodeDto(
                g.Id, g.Code, g.Name, g.ParentGroupId, g.Nature, g.AffectsGrossProfit, depth,
                directAmount, rolledUp, directLedgers, childNodes);
        }

        // Roots in this section are groups whose ParentGroupId is null or outside this section filter
        var roots = matchingGroups.Where(g => !g.ParentGroupId.HasValue || !groupIds.Contains(g.ParentGroupId.Value));
        return roots
            .Select(r => BuildNode(r, 0))
            .Where(n => n.RolledUpAmount != 0m || n.Ledgers.Count > 0 || n.Children.Count > 0)
            .ToList();
    }

    private async Task<decimal> ComputeStockValuationAsync(long? branchId, DateOnly asOfDate, CancellationToken ct)
    {
        var query = _db.ItemLedgerEntries.AsNoTracking().Where(e => e.TransactionDate <= asOfDate);
        if (branchId.HasValue)
            query = query.Where(e => e.BranchId == branchId.Value);

        var grouped = await query
            .GroupBy(e => e.ItemId)
            .Select(g => new
            {
                ItemId = g.Key,
                NetQty = g.Sum(x => x.InQuantity - x.OutQuantity),
                InQty = g.Sum(x => x.InQuantity),
                InValue = g.Sum(x => x.InQuantity * x.UnitCost)
            })
            .Where(x => x.NetQty != 0m)
            .ToListAsync(ct);

        if (grouped.Count == 0) return 0m;

        var itemIds = grouped.Select(x => x.ItemId).ToList();
        var itemFallbacks = await _db.Items.AsNoTracking()
            .Where(i => itemIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, i => i.LandingCost > 0m ? i.LandingCost : i.PurchaseRate, ct);

        decimal totalValue = 0m;
        foreach (var g in grouped)
        {
            var avgCost = g.InQty > 0m && g.InValue > 0m
                ? g.InValue / g.InQty
                : (itemFallbacks.TryGetValue(g.ItemId, out var fb) ? fb : 0m);

            totalValue += Math.Round(g.NetQty * avgCost, 2, MidpointRounding.AwayFromZero);
        }

        return Math.Round(totalValue, 2, MidpointRounding.AwayFromZero);
    }

    public async Task<DaybookReportDto> GetDaybookAsync(
        long? branchId,
        DateOnly fromDate,
        DateOnly toDate,
        string? sourceType = null,
        CancellationToken ct = default)
    {
        var query = _db.LedgerEntries.AsNoTracking()
            .Where(e => e.PostingDate >= fromDate && e.PostingDate <= toDate);

        if (branchId.HasValue) query = query.Where(e => e.BranchId == branchId.Value);
        if (!string.IsNullOrWhiteSpace(sourceType)) query = query.Where(e => e.SourceType == sourceType);

        var ledgers = await _db.Ledgers.AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.Name, ct);
        var rows = await query
            .OrderBy(e => e.PostingDate)
            .ThenBy(e => e.Id)
            .Take(1000)
            .ToListAsync(ct);

        var list = rows.Select(e => new DaybookEntryDto(
            e.Id,
            e.PostingDate,
            e.SourceType,
            e.SourceDocumentNumber,
            ledgers.TryGetValue(e.LedgerId, out var name) ? name : $"Ledger #{e.LedgerId}",
            e.Narration,
            e.DebitAmount,
            e.CreditAmount)).ToList();

        return new DaybookReportDto(fromDate, toDate, list.Sum(x => x.DebitAmount), list.Sum(x => x.CreditAmount), list);
    }

    public async Task<CashBankBookReportDto> GetCashBankBookAsync(
        long? branchId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default)
    {
        var groups = await _db.LedgerGroups.AsNoTracking().ToListAsync(ct);
        var cashBankGroupIds = groups
            .Where(g => g.Code is "CASH" or "CASH_GRP" or "BANK" or "BANK_GRP" or "BANK_OD" || g.Name.Contains("Cash", StringComparison.OrdinalIgnoreCase) || g.Name.Contains("Bank", StringComparison.OrdinalIgnoreCase))
            .Select(g => g.Id)
            .ToHashSet();

        var ledgers = await _db.Ledgers.AsNoTracking()
            .Where(l => cashBankGroupIds.Contains(l.LedgerGroupId) && l.IsActive)
            .OrderBy(l => l.Name)
            .ToListAsync(ct);

        var ledgerIds = ledgers.Select(l => l.Id).ToHashSet();
        var entriesQuery = _db.LedgerEntries.AsNoTracking().Where(e => ledgerIds.Contains(e.LedgerId) && e.PostingDate <= toDate);
        if (branchId.HasValue) entriesQuery = entriesQuery.Where(e => e.BranchId == branchId.Value);
        var entries = await entriesQuery.ToListAsync(ct);

        var accounts = new List<CashBankBookAccountDto>();
        foreach (var l in ledgers)
        {
            var signedOpen = string.Equals(l.OpeningBalanceType, "Cr", StringComparison.OrdinalIgnoreCase) ? -l.OpeningBalance : l.OpeningBalance;
            var priorDelta = entries.Where(e => e.LedgerId == l.Id && e.PostingDate < fromDate).Sum(e => e.DebitAmount - e.CreditAmount);
            var openSigned = signedOpen + priorDelta;

            var inflow = entries.Where(e => e.LedgerId == l.Id && e.PostingDate >= fromDate).Sum(e => e.DebitAmount);
            var outflow = entries.Where(e => e.LedgerId == l.Id && e.PostingDate >= fromDate).Sum(e => e.CreditAmount);
            var closeSigned = openSigned + inflow - outflow;

            accounts.Add(new CashBankBookAccountDto(
                l.Id,
                l.Code,
                l.Name,
                Math.Abs(openSigned),
                openSigned >= 0m ? "Dr" : "Cr",
                inflow,
                outflow,
                Math.Abs(closeSigned),
                closeSigned >= 0m ? "Dr" : "Cr"));
        }

        var netTotal = accounts.Sum(a => a.ClosingType == "Cr" ? -a.ClosingBalance : a.ClosingBalance);
        return new CashBankBookReportDto(fromDate, toDate, Math.Round(netTotal, 2, MidpointRounding.AwayFromZero), accounts);
    }

    public async Task<BankReconciliationReportDto> GetBankReconciliationAsync(
        long ledgerId,
        long? branchId,
        DateOnly asOfDate,
        CancellationToken ct = default)
    {
        var ledger = await _db.Ledgers.AsNoTracking().FirstOrDefaultAsync(l => l.Id == ledgerId, ct)
            ?? throw new InvalidOperationException($"Ledger #{ledgerId} not found.");

        var query = _db.LedgerEntries.AsNoTracking().Where(e => e.LedgerId == ledgerId && e.PostingDate <= asOfDate);
        if (branchId.HasValue) query = query.Where(e => e.BranchId == branchId.Value);

        var entries = await query.OrderBy(e => e.PostingDate).ThenBy(e => e.Id).ToListAsync(ct);

        var signedOpening = string.Equals(ledger.OpeningBalanceType, "Cr", StringComparison.OrdinalIgnoreCase)
            ? -ledger.OpeningBalance
            : ledger.OpeningBalance;

        var bookDelta = entries.Sum(e => e.DebitAmount - e.CreditAmount);
        var bookSigned = signedOpening + bookDelta;

        var clearedDelta = entries.Where(e => e.BankClearedDate.HasValue).Sum(e => e.DebitAmount - e.CreditAmount);
        var clearedSigned = signedOpening + clearedDelta;

        var depositsInTransit = entries.Where(e => !e.BankClearedDate.HasValue).Sum(e => e.DebitAmount);
        var unclearedPayments = entries.Where(e => !e.BankClearedDate.HasValue).Sum(e => e.CreditAmount);

        var rows = entries.Select(e => new BankReconciliationRowDto(
            e.Id,
            e.PostingDate,
            e.SourceType,
            e.SourceDocumentNumber,
            e.Narration,
            e.DebitAmount,
            e.CreditAmount,
            e.BankClearedDate,
            e.BankStatementRef,
            e.BankClearedDate.HasValue)).ToList();

        return new BankReconciliationReportDto(
            ledger.Id,
            ledger.Code,
            ledger.Name,
            asOfDate,
            Math.Abs(bookSigned),
            bookSigned >= 0m ? "Dr" : "Cr",
            Math.Abs(clearedSigned),
            clearedSigned >= 0m ? "Dr" : "Cr",
            depositsInTransit,
            unclearedPayments,
            rows);
    }

    public async Task<int> MarkBankReconciledAsync(MarkBankReconciledRequest request, CancellationToken ct = default)
    {
        if (request.Items.Count == 0) return 0;

        var ids = request.Items.Select(i => i.LedgerEntryId).Distinct().ToList();
        var entries = await _db.LedgerEntries.Where(e => ids.Contains(e.Id)).ToListAsync(ct);
        var byId = entries.ToDictionary(e => e.Id);

        int updated = 0;
        foreach (var item in request.Items)
        {
            if (!byId.TryGetValue(item.LedgerEntryId, out var entry)) continue;
            entry.BankClearedDate = item.BankClearedDate;
            entry.BankStatementRef = item.BankStatementRef?.Trim();
            updated++;
        }

        await _db.SaveChangesAsync(ct);
        return updated;
    }

    public async Task<ItemProfitReportDto> GetItemProfitReportAsync(
        long? branchId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default)
    {
        var invQuery = _db.SalesInvoices
            .AsNoTracking()
            .Include(s => s.Lines)
            .Where(s => s.InvoiceDate >= fromDate && s.InvoiceDate <= toDate);
        if (branchId.HasValue) invQuery = invQuery.Where(s => s.BranchId == branchId.Value);

        var invoices = await invQuery.ToListAsync(ct);
        var items = await _db.Items.AsNoTracking().ToDictionaryAsync(i => i.Id, ct);
        var categories = await _db.ItemCategories.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        // Average unit cost per item from materialized balances (fallback to Item.PurchaseRate)
        var balQuery = _db.ItemStockBalances.AsNoTracking().AsQueryable();
        if (branchId.HasValue) balQuery = balQuery.Where(b => b.BranchId == branchId.Value);
        var balances = await balQuery.ToListAsync(ct);
        var avgCostByItem = balances
            .GroupBy(b => b.ItemId)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var totalQty = g.Sum(x => Math.Max(0m, x.AvailableQuantity));
                    return totalQty > 0m
                        ? g.Sum(x => Math.Max(0m, x.AvailableQuantity) * x.AverageCost) / totalQty
                        : g.FirstOrDefault(x => x.AverageCost > 0m)?.AverageCost ?? 0m;
                });

        var itemStats = new Dictionary<long, (decimal Sold, decimal Returned, decimal SalesVal, decimal Cost)>();
        foreach (var inv in invoices)
        {
            foreach (var l in inv.Lines)
            {
                itemStats.TryGetValue(l.ItemId, out var acc);
                var qty = l.Quantity + l.FreeQuantity;
                items.TryGetValue(l.ItemId, out var it);
                var unitCost = avgCostByItem.TryGetValue(l.ItemId, out var ac) && ac > 0m
                    ? ac
                    : (it?.LandingCost > 0m ? it.LandingCost : (it?.PurchaseRate ?? 0m));

                if (inv.IsReturn)
                {
                    acc.Returned += qty;
                    acc.SalesVal -= l.TaxableValue;
                    acc.Cost -= qty * unitCost;
                }
                else
                {
                    acc.Sold += qty;
                    acc.SalesVal += l.TaxableValue;
                    acc.Cost += qty * unitCost;
                }
                itemStats[l.ItemId] = acc;
            }
        }

        var rows = itemStats
            .Select(kv =>
            {
                items.TryGetValue(kv.Key, out var it);
                var catName = it is not null && categories.TryGetValue(it.CategoryId, out var cn) ? cn : "General";
                var netQty = kv.Value.Sold - kv.Value.Returned;
                var sales = Math.Round(kv.Value.SalesVal, 2, MidpointRounding.AwayFromZero);
                var cost = Math.Round(kv.Value.Cost, 2, MidpointRounding.AwayFromZero);
                var profit = Math.Round(sales - cost, 2, MidpointRounding.AwayFromZero);
                var margin = sales > 0m ? Math.Round(profit * 100m / sales, 2, MidpointRounding.AwayFromZero) : 0m;
                return new ItemProfitRowDto(
                    kv.Key,
                    it?.Code ?? kv.Key.ToString(),
                    it?.Name ?? $"Item #{kv.Key}",
                    catName,
                    kv.Value.Sold,
                    kv.Value.Returned,
                    netQty,
                    sales,
                    cost,
                    profit,
                    margin);
            })
            .OrderByDescending(r => r.GrossProfit)
            .ToList();

        var totalSales = rows.Sum(r => r.NetSalesValue);
        var totalCost = rows.Sum(r => r.TotalCost);
        var totalProfit = Math.Round(totalSales - totalCost, 2, MidpointRounding.AwayFromZero);
        var overallMargin = totalSales > 0m ? Math.Round(totalProfit * 100m / totalSales, 2, MidpointRounding.AwayFromZero) : 0m;

        return new ItemProfitReportDto(fromDate, toDate, totalSales, totalCost, totalProfit, overallMargin, rows);
    }

    public async Task<DashboardSummaryDto> GetDashboardSummaryAsync(
        long? branchId,
        int expiryLookaheadDays = 30,
        CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var expiryCutoff = today.AddDays(Math.Clamp(expiryLookaheadDays, 1, 365));

        var salesQ = _db.SalesInvoices.AsNoTracking().AsQueryable();
        var purQ = _db.PurchaseInvoices.AsNoTracking().AsQueryable();
        var vchQ = _db.Vouchers.AsNoTracking().AsQueryable();
        var ageQ = _db.BillAgeings.AsNoTracking().Where(a => !a.IsFullySettled);
        var stockQ = _db.ItemStockBalances.AsNoTracking().AsQueryable();

        if (branchId.HasValue)
        {
            salesQ = salesQ.Where(s => s.BranchId == branchId.Value);
            purQ = purQ.Where(p => p.BranchId == branchId.Value);
            vchQ = vchQ.Where(v => v.BranchId == branchId.Value);
            ageQ = ageQ.Where(a => a.BranchId == branchId.Value);
            stockQ = stockQ.Where(b => b.BranchId == branchId.Value);
        }

        var monthSales = await salesQ.Where(s => s.InvoiceDate >= monthStart && s.InvoiceDate <= today).ToListAsync(ct);
        var todaySalesList = monthSales.Where(s => s.InvoiceDate == today).ToList();
        var todaySalesTotal = todaySalesList.Sum(s => s.IsReturn ? -s.GrandTotal : s.GrandTotal);
        var monthSalesTotal = monthSales.Sum(s => s.IsReturn ? -s.GrandTotal : s.GrandTotal);

        var todayPurchasesTotal = await purQ
            .Where(p => p.BillDate == today)
            .SumAsync(p => p.IsReturn ? -p.GrandTotal : p.GrandTotal, ct);

        var todayVouchers = await vchQ.Where(v => v.VoucherDate == today).ToListAsync(ct);
        var todayReceipts = todayVouchers.Where(v => v.VoucherType == VoucherType.Receipt).Sum(v => v.TotalAmount);
        var todayPayments = todayVouchers.Where(v => v.VoucherType == VoucherType.Payment).Sum(v => v.TotalAmount);

        var cashBankBook = await GetCashBankBookAsync(branchId, new DateOnly(today.Year, 1, 1), today, ct);
        decimal cashBal = 0m, bankBal = 0m;
        var groups = await _db.LedgerGroups.AsNoTracking().ToDictionaryAsync(g => g.Id, g => g.Code, ct);
        var ledgers = await _db.Ledgers.AsNoTracking().ToDictionaryAsync(l => l.Id, ct);
        foreach (var acc in cashBankBook.Accounts)
        {
            var signed = acc.ClosingType == "Cr" ? -acc.ClosingBalance : acc.ClosingBalance;
            ledgers.TryGetValue(acc.LedgerId, out var ledger);
            var gCode = ledger is not null && groups.TryGetValue(ledger.LedgerGroupId, out var gc) ? gc : string.Empty;
            if (string.Equals(gCode, "BANK", StringComparison.OrdinalIgnoreCase) || acc.LedgerName.Contains("Bank", StringComparison.OrdinalIgnoreCase))
                bankBal += signed;
            else
                cashBal += signed;
        }

        var pendingAgeings = await ageQ.ToListAsync(ct);
        var receivables = pendingAgeings.Where(a => a.AgeingType == "Receivable").Sum(a => a.BillAmount - a.SettledAmount);
        var payables = pendingAgeings.Where(a => a.AgeingType == "Payable").Sum(a => a.BillAmount - a.SettledAmount);

        var pendingApprovals = await _db.ApprovalRecords.AsNoTracking()
            .CountAsync(r => r.Status == DocumentApprovalStatus.PendingApproval && (!branchId.HasValue || r.BranchId == branchId.Value), ct);

        var itemsDict = await _db.Items.AsNoTracking().Where(i => i.IsActive).ToDictionaryAsync(i => i.Id, ct);
        var stockRows = await stockQ.ToListAsync(ct);
        var qtyByItem = stockRows.GroupBy(b => b.ItemId).ToDictionary(g => g.Key, g => g.Sum(x => x.AvailableQuantity));

        var lowStock = itemsDict.Values
            .Where(i => i.ReorderLevel > 0)
            .Select(i => new
            {
                Item = i,
                Qty = qtyByItem.TryGetValue(i.Id, out var q) ? q : 0m
            })
            .Where(x => x.Qty <= x.Item.ReorderLevel)
            .OrderBy(x => x.Qty - x.Item.ReorderLevel)
            .Select(x => new DashboardLowStockAlertDto(x.Item.Id, x.Item.Code, x.Item.Name, x.Qty, x.Item.ReorderLevel))
            .ToList();

        var expiring = stockRows
            .Where(b => b.ExpiryDate.HasValue && b.ExpiryDate.Value <= expiryCutoff && b.AvailableQuantity > 0)
            .OrderBy(b => b.ExpiryDate)
            .Select(b => new DashboardExpiringBatchDto(
                b.ItemId,
                itemsDict.TryGetValue(b.ItemId, out var it) ? it.Name : $"Item #{b.ItemId}",
                b.BatchNo,
                b.ExpiryDate!.Value,
                b.AvailableQuantity))
            .ToList();

        var customers = await _db.Customers.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var recentSalesRows = await salesQ.OrderByDescending(s => s.Id).Take(6).ToListAsync(ct);
        var recentSales = recentSalesRows.Select(s => new DashboardRecentSaleDto(
            s.Id,
            s.InvoiceNumber,
            s.InvoiceDate,
            customers.TryGetValue(s.CustomerId, out var cn) ? cn : $"Customer #{s.CustomerId}",
            s.GrandTotal)).ToList();

        return new DashboardSummaryDto(
            today,
            todaySalesList.Count,
            Math.Round(todaySalesTotal, 2, MidpointRounding.AwayFromZero),
            Math.Round(monthSalesTotal, 2, MidpointRounding.AwayFromZero),
            Math.Round(todayPurchasesTotal, 2, MidpointRounding.AwayFromZero),
            Math.Round(todayReceipts, 2, MidpointRounding.AwayFromZero),
            Math.Round(todayPayments, 2, MidpointRounding.AwayFromZero),
            Math.Round(cashBal, 2, MidpointRounding.AwayFromZero),
            Math.Round(bankBal, 2, MidpointRounding.AwayFromZero),
            Math.Round(receivables, 2, MidpointRounding.AwayFromZero),
            Math.Round(payables, 2, MidpointRounding.AwayFromZero),
            pendingApprovals,
            lowStock.Count,
            expiring.Count,
            lowStock.Take(6).ToList(),
            expiring.Take(6).ToList(),
            recentSales);
    }
}
