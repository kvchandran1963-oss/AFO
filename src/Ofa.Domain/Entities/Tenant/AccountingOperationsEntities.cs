using Ofa.Domain.Common;
using Ofa.Domain.Enums;

namespace Ofa.Domain.Entities.Tenant;

/// <summary>
/// Per-financial-year carried-forward ledger opening balance snapshot (supports delayed post-audit sync).
/// </summary>
public sealed class FyOpeningBalanceSnapshot : BaseEntity
{
    public long FinancialYearId { get; set; }
    public long? BranchId { get; set; }
    public long LedgerId { get; set; }
    public decimal OpeningDebit { get; set; }
    public decimal OpeningCredit { get; set; }
    public bool IsManualOverride { get; set; }
    public DateTime SyncedAtUtc { get; set; }
}

/// <summary>
/// Per-financial-year carried-forward closing stock snapshot (supports batch-wise delayed sync).
/// </summary>
public sealed class FyOpeningStockSnapshot : BaseEntity
{
    public long FinancialYearId { get; set; }
    public long BranchId { get; set; }
    public long GodownId { get; set; }
    public long ItemId { get; set; }
    public string BatchNo { get; set; } = string.Empty;
    public DateOnly? ExpiryDate { get; set; }
    public decimal OpeningQuantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal TotalValue { get; set; }
    public DateTime SyncedAtUtc { get; set; }
}

/// <summary>
/// Post-dated & cleared cheque register for Receivables & Payables.
/// </summary>
public sealed class ChequeRegisterEntry : BranchScopedEntity
{
    public long FinancialYearId { get; set; }
    public ChequeDirection Direction { get; set; } = ChequeDirection.Received;
    public string ChequeNumber { get; set; } = string.Empty;
    public DateOnly ChequeDate { get; set; }
    public string? DrawerBankName { get; set; }
    public long BankLedgerId { get; set; }
    public long PartyLedgerId { get; set; }
    public decimal Amount { get; set; }
    public ChequeStatus Status { get; set; } = ChequeStatus.Pending;
    public DateOnly? ClearedOrBouncedDate { get; set; }
    public long? VoucherId { get; set; }
    public long? ReversalVoucherId { get; set; }
    public string? Remarks { get; set; }
}

/// <summary>
/// Stock Journal, Physical Stock verification, and Damage / Write-Off adjustments.
/// </summary>
public sealed class StockAdjustment : BranchScopedEntity
{
    public long DocumentTypeId { get; set; }
    public long FinancialYearId { get; set; }
    public string AdjustmentNumber { get; set; } = string.Empty;
    public DateOnly AdjustmentDate { get; set; }
    public long GodownId { get; set; }
    public StockAdjustmentKind Kind { get; set; } = StockAdjustmentKind.PhysicalStock;
    public decimal TotalValue { get; set; }
    public bool IsPosted { get; set; }
    public string? Remarks { get; set; }

    public ICollection<StockAdjustmentLine> Lines { get; set; } = [];
}

public sealed class StockAdjustmentLine : BaseEntity
{
    public long StockAdjustmentId { get; set; }
    public long ItemId { get; set; }
    public string? BatchNo { get; set; }
    public decimal SystemQuantity { get; set; }
    public decimal CountedOrDeltaQuantity { get; set; }
    public decimal VarianceQuantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal VarianceValue { get; set; }

    public StockAdjustment? StockAdjustment { get; set; }
}
