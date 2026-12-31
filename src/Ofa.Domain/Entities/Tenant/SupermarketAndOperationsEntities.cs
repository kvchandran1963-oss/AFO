using Ofa.Domain.Common;

namespace Ofa.Domain.Entities.Tenant;

public enum ShoppingTokenStatus
{
    Open = 1,
    PartiallyBilled = 2,
    Completed = 3,
    Cancelled = 4
}

public enum TokenCaptureMethod
{
    BarcodeCard = 1,
    QrSlip = 2,
    CustomerPhone = 3,
    RfidBasket = 4,
    OfflineSync = 5
}

/// <summary>
/// Supermarket multi-floor customer shopping token (e.g. 6 floors feeding one unified basket/token).
/// Supports merging all floors into 1 invoice or splitting into multiple invoices by floor/items.
/// </summary>
public sealed class ShoppingToken : BaseEntity
{
    public long BranchId { get; set; }
    public string TokenCode { get; set; } = string.Empty; // e.g. TKN-20261228-0042 or RFID Basket ID
    public TokenCaptureMethod CaptureMethod { get; set; } = TokenCaptureMethod.BarcodeCard;
    public long? CustomerId { get; set; }
    public string? CustomerName { get; set; }
    public string? CustomerPhone { get; set; }
    public string? RfidBasketCode { get; set; }
    public ShoppingTokenStatus Status { get; set; } = ShoppingTokenStatus.Open;
    public DateOnly BusinessDate { get; set; }

    public ICollection<ShoppingTokenLine> Lines { get; set; } = [];
}

public sealed class ShoppingTokenLine : BaseEntity
{
    public long ShoppingTokenId { get; set; }
    public string FloorCode { get; set; } = "FL-1"; // FL-1 .. FL-6
    public string FloorName { get; set; } = "Floor 1";
    public long GodownId { get; set; }
    public long? CounterTerminalId { get; set; }
    public long ItemId { get; set; }
    public long? ColourId { get; set; }
    public long? SizeId { get; set; }
    public long? DesignId { get; set; }
    public string? BatchNo { get; set; }
    public decimal Quantity { get; set; }
    public decimal BilledQuantity { get; set; }
    public decimal RemainingQuantity => Quantity - BilledQuantity;
    public decimal UnitPrice { get; set; }
    public decimal DiscountPercent { get; set; }
    public long? SalesInvoiceId { get; set; } // Linked once billed (supports partial split!)
    public string? ClientCorrelationId { get; set; } // Idempotency for offline floor sync

    public ShoppingToken? ShoppingToken { get; set; }
}

public sealed class StockTransfer : BranchScopedEntity
{
    public long DocumentTypeId { get; set; }
    public long FinancialYearId { get; set; }
    public string TransferNumber { get; set; } = string.Empty;
    public DateOnly TransferDate { get; set; }
    public long SourceGodownId { get; set; }
    public long TargetBranchId { get; set; }
    public long TargetGodownId { get; set; }
    public decimal TotalValue { get; set; }
    public bool IsPosted { get; set; }
    public string? Notes { get; set; }

    public ICollection<StockTransferLine> Lines { get; set; } = [];
}

public sealed class StockTransferLine : BaseEntity
{
    public long StockTransferId { get; set; }
    public long ItemId { get; set; }
    public string? BatchNo { get; set; }
    public decimal Quantity { get; set; }
    public decimal TransferRate { get; set; }
    public decimal LineTotal { get; set; }

    public StockTransfer? StockTransfer { get; set; }
}

public sealed class BillOfMaterial : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public long FinishedItemId { get; set; }
    public decimal StandardOutputQty { get; set; } = 1m;
    public bool IsActive { get; set; } = true;

    public ICollection<BomMaterialLine> Materials { get; set; } = [];
    public ICollection<BomOverheadLine> Overheads { get; set; } = [];
}

public sealed class BomMaterialLine : BaseEntity
{
    public long BillOfMaterialId { get; set; }
    public long RawItemId { get; set; }
    public decimal Quantity { get; set; }
    public decimal WastagePercent { get; set; }

    public BillOfMaterial? BillOfMaterial { get; set; }
}

public sealed class BomOverheadLine : BaseEntity
{
    public long BillOfMaterialId { get; set; }
    public long ExpenseLedgerId { get; set; }
    public decimal Amount { get; set; }

    public BillOfMaterial? BillOfMaterial { get; set; }
}

public sealed class ProductionEntry : BranchScopedEntity
{
    public long DocumentTypeId { get; set; }
    public long FinancialYearId { get; set; }
    public long BillOfMaterialId { get; set; }
    public string EntryNumber { get; set; } = string.Empty;
    public DateOnly ProductionDate { get; set; }
    public long RawMaterialGodownId { get; set; }
    public long FinishedGoodsGodownId { get; set; }
    public decimal ProducedQuantity { get; set; }
    public string? OutputBatchNo { get; set; }
    public decimal TotalMaterialCost { get; set; }
    public decimal TotalOverheadCost { get; set; }
    public decimal UnitProductionCost { get; set; }
    public bool IsPosted { get; set; }
}
