using Ofa.Domain.Common;

namespace Ofa.Domain.Entities.Tenant;

public sealed class StateMaster : BaseEntity
{
    public string Code { get; set; } = string.Empty; // GST State Code e.g. "32"
    public string Name { get; set; } = string.Empty;
    public string? RegionalName { get; set; }
    public string CountryCode { get; set; } = "IN";
    public bool IsActive { get; set; } = true;
}

public sealed class DistrictMaster : BaseEntity
{
    public long StateId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public sealed class AreaMaster : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? RegionalName { get; set; }
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class RouteMaster : BaseEntity
{
    public long AreaId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? RegionalName { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class CustomerTypeMaster : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal DefaultDiscountPercent { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class SalesAgent : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? RegionalName { get; set; }
    public string AgentType { get; set; } = "Agent"; // Agent | Salesman | Telecaller
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public bool IsPercentage { get; set; } = true;
    public decimal CommissionPercent { get; set; }
    public long? LedgerId { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class CurrencyMaster : BaseEntity
{
    public string Code { get; set; } = "INR";
    public string Name { get; set; } = "Indian Rupee";
    public string? RegionalName { get; set; }
    public string Symbol { get; set; } = "₹";
    public decimal ExchangeRate { get; set; } = 1m;
    public string? MajorUnit { get; set; } = "Rupees";
    public string? MinorUnit { get; set; } = "Paise";
    public bool IsBaseCurrency { get; set; }
    public bool IsTaxApplicable { get; set; } = true;
    public bool IsActive { get; set; } = true;
}

public sealed class BankMaster : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string BankName { get; set; } = string.Empty;
    public string? BranchName { get; set; }
    public string AccountNumber { get; set; } = string.Empty;
    public string IfscCode { get; set; } = string.Empty;
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public long? LedgerId { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class DriverMaster : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? LicenseNo { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class VehicleMaster : BaseEntity
{
    public string VehicleNumber { get; set; } = string.Empty;
    public string VehicleType { get; set; } = "Delivery Van"; // Delivery Van | Truck | Two-Wheeler | Car | Other
    public string? Brand { get; set; }
    public string? Model { get; set; }
    public long? DriverId { get; set; }
    public long? CustomerId { get; set; }
    public DateOnly? InsuranceExpiry { get; set; }
    public DateOnly? PermitExpiry { get; set; }
    public decimal LastOdometerKm { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class CouponMaster : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DateOnly? ValidFrom { get; set; }
    public DateOnly? ValidTo { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal MinimumBillAmount { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class LoyaltyPointSetting : BaseEntity
{
    public decimal MinPointsToRedeem { get; set; } = 100m;
    public decimal OneCurrencyEquivalentPoints { get; set; } = 100m;
    public decimal OnePointEquivalentCurrency { get; set; } = 1m;
    public bool IsActive { get; set; } = true;
}

public sealed class PosTerminalDevice : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string DeviceNumber { get; set; } = string.Empty;
    public long BranchId { get; set; }
    public long GodownId { get; set; }
    public bool AllowRateEdit { get; set; } = true;
    public bool AllowNegativeStock { get; set; }
    public string RateTier { get; set; } = "SalesRate";
    public string CustomerScope { get; set; } = "All"; // All | Own | Allocated
    public string BrandScope { get; set; } = "All"; // All | Allocated
    public string ItemScope { get; set; } = "All"; // All | ByCategory | ByBrand | BySupplier
    public string? AllocatedCategoryIds { get; set; }
    public string? AllocatedBrandIds { get; set; }
    public string? AllocatedSupplierIds { get; set; }
    public string? AllocatedAreaIds { get; set; }
    public string? AllocatedRouteIds { get; set; }
    public long? DefaultSalesDocTypeId { get; set; }
    public long? DefaultOrderDocTypeId { get; set; }
    public long? DefaultReturnDocTypeId { get; set; }
    public long? DefaultReceiptDocTypeId { get; set; }
    public long? AssignedUserId { get; set; }
    public bool CanViewPurchaseRate { get; set; } = false;
    public decimal MaxDiscountPercent { get; set; } = 100m;
    public string? Platform { get; set; }
    public string? AppVersion { get; set; }
    public DateTime? LastSyncAtUtc { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class MobileLocationLog : BaseEntity
{
    public string DeviceNumber { get; set; } = string.Empty;
    public long UserId { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string ActivityType { get; set; } = "Travel"; // Travel | Visit | Sale | Return | Receipt | DayStart | DayEnd | NoSale
    public long? CustomerId { get; set; }
    public string? ReferenceNumber { get; set; }
    public string? Notes { get; set; }
    public int? BatteryPercent { get; set; }
    public DateTime CapturedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class MobileIdempotencyRecord : BaseEntity
{
    public string ClientOfflineId { get; set; } = string.Empty;
    public string EntityKind { get; set; } = string.Empty; // Customer | Order | Sale | Receipt
    public long CreatedEntityId { get; set; }
    public string CreatedDocumentNumber { get; set; } = string.Empty;
}

public sealed class PrinterConfig : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string PrinterType { get; set; } = "Thermal"; // Thermal | Inkjet | Laser | Barcode | DotMatrix
    public string? ConnectionName { get; set; }
    public int PaperWidthMm { get; set; } = 80;
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
}
