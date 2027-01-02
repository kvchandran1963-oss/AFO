using Ofa.Domain.Common;
using Ofa.Domain.Enums;

namespace Ofa.Domain.Entities.Tenant;

public enum DocumentApprovalStatus
{
    NotRequired = 0,
    PendingApproval = 1,
    Approved = 2,
    Rejected = 3
}

public enum VoucherType
{
    Payment = 1,
    Receipt = 2,
    Journal = 3,
    Contra = 4,
    DebitNote = 5,
    CreditNote = 6
}

/// <summary>
/// Configurable approval rule: tenants/branches can disable approval completely or require 1+ levels above an amount threshold.
/// </summary>
public sealed class ApprovalRule : BaseEntity
{
    public DocumentTransactionKind TransactionKind { get; set; }
    public long? BranchId { get; set; }
    public bool IsApprovalRequired { get; set; }
    public int RequiredLevels { get; set; } = 1;
    public decimal AutoApproveBelowAmount { get; set; }
    public long? ApproverRoleId { get; set; }
    public bool RequireManagerPin { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ApprovalRecord : BaseEntity
{
    public DocumentTransactionKind TransactionKind { get; set; }
    public long DocumentId { get; set; }
    public string DocumentNumber { get; set; } = string.Empty;
    public long BranchId { get; set; }
    public decimal DocumentAmount { get; set; }
    public int Level { get; set; } = 1;
    public DocumentApprovalStatus Status { get; set; } = DocumentApprovalStatus.PendingApproval;
    public long? ActionByUserId { get; set; }
    public DateTime? ActionAtUtc { get; set; }
    public string? Remarks { get; set; }
}

public sealed class SalesOrder : BranchScopedEntity
{
    public long DocumentTypeId { get; set; }
    public long FinancialYearId { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public DateOnly OrderDate { get; set; }
    public DateOnly? ExpectedDeliveryDate { get; set; }
    public long CustomerId { get; set; }
    public long GodownId { get; set; }
    public decimal TaxableTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal CessTotal { get; set; }
    public decimal GrandTotal { get; set; }
    public string Status { get; set; } = "Open"; // Open | Partial | Converted | Cancelled
    public DocumentApprovalStatus ApprovalStatus { get; set; } = DocumentApprovalStatus.NotRequired;
    public string? Notes { get; set; }

    public string? BillingName { get; set; }
    public string? CustomerPhone { get; set; }
    public string? BillingAddress { get; set; }
    public string SupplyType { get; set; } = "B2C";
    public string TaxMode { get; set; } = "Excluded";
    public string PriceTier { get; set; } = "SalesRate";
    public string PaymentMode { get; set; } = "Credit";
    public long? TransporterId { get; set; }
    public long? CostCentreId { get; set; }
    public long? AgentId { get; set; }
    public long? SalesmanId { get; set; }
    public long? AreaId { get; set; }
    public long? RouteId { get; set; }
    public DateOnly? DueDate { get; set; }
    public string? ReferenceNumber { get; set; }
    public string? VehicleNumber { get; set; }
    public string? TransportMode { get; set; }
    public decimal CoolieAmount { get; set; }
    public decimal FreightAmount { get; set; }
    public decimal OtherCharges { get; set; }
    public decimal RoundOff { get; set; }
    public string? ShippingName { get; set; }
    public string? ShippingAddress { get; set; }
    public string? ShippingGstin { get; set; }
    public string? ShippingStateCode { get; set; }
    public string? PaymentTerms { get; set; }
    public string? AdditionalLedgersJson { get; set; }

    public ICollection<SalesOrderLine> Lines { get; set; } = [];
}

public sealed class SalesOrderLine : BaseEntity
{
    public long SalesOrderId { get; set; }
    public long ItemId { get; set; }
    public decimal Quantity { get; set; }
    public decimal FulfilledQuantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal GstPercent { get; set; }
    public decimal CgstAmount { get; set; }
    public decimal SgstAmount { get; set; }
    public decimal IgstAmount { get; set; }
    public decimal CessAmount { get; set; }
    public decimal LineTotal { get; set; }

    public SalesOrder? SalesOrder { get; set; }
}

public sealed class SalesInvoice : BranchScopedEntity
{
    public long DocumentTypeId { get; set; }
    public long FinancialYearId { get; set; }
    public long? SalesOrderId { get; set; }
    public bool IsReturn { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public DateOnly InvoiceDate { get; set; }
    public long CustomerId { get; set; }
    public long GodownId { get; set; }
    public long? TransporterId { get; set; }
    public string PaymentMode { get; set; } = "Credit"; // Cash | Credit | Bank
    public long? CostCentreId { get; set; }
    public decimal TaxableTotal { get; set; }
    public decimal CgstTotal { get; set; }
    public decimal SgstTotal { get; set; }
    public decimal IgstTotal { get; set; }
    public decimal CessTotal { get; set; }
    public decimal CigaretteCessTotal { get; set; }
    public decimal OtherCharges { get; set; }
    public decimal RoundOff { get; set; }
    public decimal GrandTotal { get; set; }
    public bool IsPosted { get; set; }
    public DocumentApprovalStatus ApprovalStatus { get; set; } = DocumentApprovalStatus.NotRequired;
    public string? Narration { get; set; }

    // Extended PHP commercial / payment / logistics / E-Way / export fields
    public string? BillingName { get; set; }
    public string? CustomerPhone { get; set; }
    public string? BillingAddress { get; set; }
    public string SupplyType { get; set; } = "B2C"; // B2C | B2B | Export
    public string TaxMode { get; set; } = "Excluded"; // Excluded | Included
    public string PriceTier { get; set; } = "SalesRate";
    public decimal CashAmount { get; set; }
    public decimal BankAmount { get; set; }
    public decimal CreditAmount { get; set; }
    public long? BankLedgerId { get; set; }
    public decimal CashTendered { get; set; }
    public decimal BalanceAmount { get; set; }
    public long? AgentId { get; set; }
    public long? SalesmanId { get; set; }
    public long? AreaId { get; set; }
    public long? RouteId { get; set; }
    public string? PackedBy { get; set; }
    public string? PackingDetails { get; set; }
    public DateOnly? DeliveryDate { get; set; }
    public DateOnly? DueDate { get; set; }
    public string? ReferenceNumber { get; set; }
    public string? VehicleNumber { get; set; }
    public string? TransportMode { get; set; }
    public decimal CoolieAmount { get; set; }
    public decimal FreightAmount { get; set; }
    public string? EWayBillNumber { get; set; }
    public DateOnly? EWayBillDate { get; set; }
    public string? ShippingName { get; set; }
    public string? ShippingAddress { get; set; }
    public string? ShippingGstin { get; set; }
    public string? ShippingStateCode { get; set; }
    public string? ShippingTerms { get; set; }
    public string? PaymentTerms { get; set; }
    public string? CouponCode { get; set; }
    public decimal CouponDiscount { get; set; }
    public decimal RedeemPoints { get; set; }
    public decimal RedeemAmount { get; set; }
    public decimal ExchangeAmount { get; set; }
    public string? ExchangeReference { get; set; }
    public string? AdditionalLedgersJson { get; set; }

    public ICollection<SalesInvoiceLine> Lines { get; set; } = [];
}

public sealed class SalesInvoiceLine : BaseEntity
{
    public long SalesInvoiceId { get; set; }
    public long ItemId { get; set; }
    public long GodownId { get; set; }
    public long? ColourId { get; set; }
    public long? SizeId { get; set; }
    public long? DesignId { get; set; }
    public string? BatchNo { get; set; }
    public string? SerialOrChassisNo { get; set; }
    public string? ExtraDetails { get; set; }
    public decimal Quantity { get; set; }
    public decimal FreeQuantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxableValue { get; set; }
    public decimal GstPercent { get; set; }
    public decimal CgstAmount { get; set; }
    public decimal SgstAmount { get; set; }
    public decimal IgstAmount { get; set; }
    public decimal AdditionalCessAmount { get; set; }
    public decimal CigaretteCessAmount { get; set; }
    public decimal LineTotal { get; set; }

    public SalesInvoice? SalesInvoice { get; set; }
}

public sealed class PurchaseInvoice : BranchScopedEntity
{
    public long DocumentTypeId { get; set; }
    public long FinancialYearId { get; set; }
    public bool IsReturn { get; set; }
    public string BillNumber { get; set; } = string.Empty;
    public string? SupplierInvoiceNo { get; set; }
    public DateOnly BillDate { get; set; }
    public long SupplierId { get; set; }
    public long GodownId { get; set; }
    public string PaymentMode { get; set; } = "Credit";
    public decimal TaxableTotal { get; set; }
    public decimal CgstTotal { get; set; }
    public decimal SgstTotal { get; set; }
    public decimal IgstTotal { get; set; }
    public decimal CessTotal { get; set; }
    public decimal CigaretteCessTotal { get; set; }
    public decimal OtherCharges { get; set; }
    public decimal RoundOff { get; set; }
    public decimal GrandTotal { get; set; }
    public bool IsPosted { get; set; }
    public DocumentApprovalStatus ApprovalStatus { get; set; } = DocumentApprovalStatus.NotRequired;
    public string? Narration { get; set; }

    public long? CurrencyId { get; set; }
    public decimal ExchangeRate { get; set; } = 1m;
    public decimal CurrencyGrandTotal { get; set; }
    public DateOnly? DueDate { get; set; }
    public decimal CoolieAmount { get; set; }
    public decimal FreightAmount { get; set; }
    public decimal CashAmount { get; set; }
    public decimal BankAmount { get; set; }
    public decimal CreditAmount { get; set; }
    public long? BankLedgerId { get; set; }
    public string? AdditionalLedgersJson { get; set; }
    public string TaxMode { get; set; } = "Excluded";
    public long? TransporterId { get; set; }
    public long? CostCentreId { get; set; }
    public long? SalesmanId { get; set; }
    public long? AreaId { get; set; }
    public long? RouteId { get; set; }
    public string? ReferenceNumber { get; set; }
    public DateOnly? DeliveryDate { get; set; }
    public string? VehicleNumber { get; set; }
    public string? TransportMode { get; set; }
    public string? EWayBillNumber { get; set; }
    public DateOnly? EWayBillDate { get; set; }
    public string? ShippingName { get; set; }
    public string? ShippingAddress { get; set; }
    public string? ShippingGstin { get; set; }
    public string? ShippingStateCode { get; set; }
    public string? PaymentTerms { get; set; }

    public ICollection<PurchaseInvoiceLine> Lines { get; set; } = [];
}

public sealed class PurchaseInvoiceLine : BaseEntity
{
    public long PurchaseInvoiceId { get; set; }
    public long ItemId { get; set; }
    public long GodownId { get; set; }
    public long? ColourId { get; set; }
    public long? SizeId { get; set; }
    public long? DesignId { get; set; }
    public string? BatchNo { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    public string? SerialOrChassisNo { get; set; }
    public string? ExtraDetails { get; set; }
    public decimal Quantity { get; set; }
    public decimal FreeQuantity { get; set; }
    public decimal PurchaseRate { get; set; }
    public decimal Mrp { get; set; }
    public decimal SalesRate { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxableValue { get; set; }
    public decimal GstPercent { get; set; }
    public decimal CgstAmount { get; set; }
    public decimal SgstAmount { get; set; }
    public decimal IgstAmount { get; set; }
    public decimal AdditionalCessAmount { get; set; }
    public decimal CigaretteCessAmount { get; set; }
    public decimal LineTotal { get; set; }

    public PurchaseInvoice? PurchaseInvoice { get; set; }
}

public sealed class Voucher : BranchScopedEntity
{
    public long DocumentTypeId { get; set; }
    public long FinancialYearId { get; set; }
    public VoucherType VoucherType { get; set; }
    public string VoucherNumber { get; set; } = string.Empty;
    public DateOnly VoucherDate { get; set; }
    public decimal TotalAmount { get; set; }
    public string? ReferenceNumber { get; set; }
    public string? ChequeNumber { get; set; }
    public DateOnly? ChequeDate { get; set; }
    public string? Narration { get; set; }
    public bool IsPosted { get; set; }
    public DocumentApprovalStatus ApprovalStatus { get; set; } = DocumentApprovalStatus.NotRequired;

    public ICollection<VoucherLine> Lines { get; set; } = [];
    public ICollection<BillAgeingAllocation> AgeingAllocations { get; set; } = [];
}

public sealed class VoucherLine : BaseEntity
{
    public long VoucherId { get; set; }
    public long LedgerId { get; set; }
    public long? CostCentreId { get; set; }
    public decimal DebitAmount { get; set; }
    public decimal CreditAmount { get; set; }
    public string? LineNarration { get; set; }

    public Voucher? Voucher { get; set; }
}

/// <summary>
/// Immutable stock movement event log.
/// </summary>
public sealed class ItemLedgerEntry : BaseEntity
{
    public long BranchId { get; set; }
    public long GodownId { get; set; }
    public long FinancialYearId { get; set; }
    public long ItemId { get; set; }
    public string BatchNo { get; set; } = string.Empty;
    public DateOnly TransactionDate { get; set; }
    public string SourceType { get; set; } = string.Empty; // Sales | Purchase | SalesReturn | PurchaseReturn | Transfer | Production
    public long SourceDocumentId { get; set; }
    public string SourceDocumentNumber { get; set; } = string.Empty;
    public decimal InQuantity { get; set; }
    public decimal OutQuantity { get; set; }
    public decimal UnitCost { get; set; }
}

/// <summary>
/// Materialized O(1) stock balance per (Branch, Godown, Item, Batch) with per-batch pricing &amp; expiry.
/// </summary>
public sealed class ItemStockBalance : BaseEntity
{
    public long BranchId { get; set; }
    public long GodownId { get; set; }
    public long ItemId { get; set; }
    public string BatchNo { get; set; } = string.Empty;
    public DateOnly? ManufactureDate { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    public decimal AvailableQuantity { get; set; }
    public decimal AverageCost { get; set; }
    public decimal BatchMrp { get; set; }
    public decimal BatchSalesRate { get; set; }
    public string? BatchBarcode { get; set; }
}

/// <summary>
/// Double-entry accounting ledger posting.
/// </summary>
public sealed class LedgerEntry : BaseEntity
{
    public long BranchId { get; set; }
    public long FinancialYearId { get; set; }
    public long LedgerId { get; set; }
    public long? CostCentreId { get; set; }
    public DateOnly PostingDate { get; set; }
    public string SourceType { get; set; } = string.Empty; // Sales | Purchase | Voucher
    public long SourceDocumentId { get; set; }
    public string SourceDocumentNumber { get; set; } = string.Empty;
    public decimal DebitAmount { get; set; }
    public decimal CreditAmount { get; set; }
    public string? Narration { get; set; }
    public DateOnly? BankClearedDate { get; set; }
    public string? BankStatementRef { get; set; }
}

/// <summary>
/// Materialized O(1) ledger period balance per (Branch, FinancialYear, Ledger).
/// </summary>
public sealed class LedgerBalance : BaseEntity
{
    public long BranchId { get; set; }
    public long FinancialYearId { get; set; }
    public long LedgerId { get; set; }
    public decimal TotalDebit { get; set; }
    public decimal TotalCredit { get; set; }
}

/// <summary>
/// Bill-by-bill Receivable/Payable ageing document row.
/// </summary>
public sealed class BillAgeing : BaseEntity
{
    public long BranchId { get; set; }
    public long FinancialYearId { get; set; }
    public long PartyLedgerId { get; set; }
    public string AgeingType { get; set; } = "Receivable"; // Receivable | Payable
    public string SourceType { get; set; } = string.Empty; // Sales | Purchase
    public long SourceDocumentId { get; set; }
    public string BillNumber { get; set; } = string.Empty;
    public DateOnly BillDate { get; set; }
    public DateOnly DueDate { get; set; }
    public decimal BillAmount { get; set; }
    public decimal SettledAmount { get; set; }
    public decimal PendingAmount => BillAmount - SettledAmount;
    public bool IsFullySettled { get; set; }
}

public sealed class BillAgeingAllocation : BaseEntity
{
    public long VoucherId { get; set; }
    public long BillAgeingId { get; set; }
    public decimal AllocatedAmount { get; set; }

    public Voucher? Voucher { get; set; }
    public BillAgeing? BillAgeing { get; set; }
}
