namespace Ofa.Domain.Enums;

public enum TenantStatus
{
    Provisioning = 1,
    Active = 2,
    Suspended = 3,
    Inactive = 4,
    ProvisioningFailed = 5
}

public enum ProvisioningState
{
    Pending = 1,
    Running = 2,
    Completed = 3,
    Failed = 4
}

public enum PackageKind
{
    BasePlan = 1,
    AddOn = 2
}

public enum SettingScope
{
    Company = 1,
    Branch = 2,
    Godown = 3,
    User = 4,
    Terminal = 5
}

public enum SettingDataType
{
    Bool = 1,
    Int = 2,
    Decimal = 3,
    Percent = 4,
    Money = 5,
    Text = 6,
    Enum = 7,
    MultiEnum = 8,
    Ref = 9,
    Json = 10
}

public enum DocumentTransactionKind
{
    Sales = 1,
    SalesReturn = 2,
    SalesQuotation = 3,
    SalesOrder = 4,
    PosSale = 5,
    Purchase = 6,
    PurchaseReturn = 7,
    PurchaseOrder = 8,
    PaymentVoucher = 9,
    ReceiptVoucher = 10,
    JournalVoucher = 11,
    ContraVoucher = 12,
    CreditNote = 13,
    DebitNote = 14,
    StockTransfer = 15,
    StockJournal = 16,
    ProductionEntry = 17,
    DeliveryNote = 18
}

public enum TaxSystemType
{
    Gst = 1,
    Vat = 2,
    None = 3
}

public enum CessCalculationType
{
    Percentage = 1,
    FixedPerUnit = 2,
    PercentagePlusFixed = 3
}

public enum BranchSyncEntityType
{
    ItemMaster = 1,
    Purchase = 2,
    PriceList = 3,
    StockTransfer = 4,
    ProductionEntry = 5,
    Sales = 6
}

public enum BranchSyncFilterMode
{
    AllEligible = 1,
    IncludeSelected = 2,
    ExcludeSelected = 3
}

public enum RateAdjustmentMode
{
    KeepSame = 1,
    ScaleByPercentage = 2,
    MarkupPercentage = 3
}

public enum SyncOverrideAction
{
    SyncWithCustomRate = 1,
    SkipSync = 2
}

public enum BarcodeSourceType
{
    ItemMaster = 1,
    PurchaseInvoice = 2,
    OpeningStock = 3,
    ProductionOutput = 4
}

public enum EWayTransportMode
{
    Road = 1,
    Rail = 2,
    Air = 3,
    Ship = 4
}

public enum EInvoiceSupplyType
{
    B2B = 1,
    SezWithPayment = 2,
    SezWithoutPayment = 3,
    ExportWithPayment = 4,
    ExportWithoutPayment = 5,
    DeemedExport = 6
}

public enum FinancialYearSplitMode
{
    ContinueWithoutSplit = 1,
    SplitPerFinancialYear = 2,
    SplitByDate = 3
}

public enum FyOpeningSyncStatus
{
    NotRequired = 0,
    PendingSync = 1,
    Synced = 2,
    SkippedBySetting = 3
}

public enum ChequeDirection
{
    Received = 1,
    Issued = 2
}

public enum ChequeStatus
{
    Pending = 1,
    Cleared = 2,
    Bounced = 3,
    Cancelled = 4
}

public enum StockAdjustmentKind
{
    PhysicalStock = 1,
    StockIncrease = 2,
    StockDecrease = 3,
    DamageWriteOff = 4
}
