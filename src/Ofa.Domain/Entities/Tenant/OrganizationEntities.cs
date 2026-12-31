using Ofa.Domain.Common;
using Ofa.Domain.Enums;

namespace Ofa.Domain.Entities.Tenant;

public sealed class Company : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? LegalName { get; set; }
    public string? Gstin { get; set; }
    public string? Pan { get; set; }
    public string? FssaiNo { get; set; }
    public string StateCode { get; set; } = "32"; // e.g., 32 = Kerala
    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? City { get; set; }
    public string? PinCode { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string CurrencyCode { get; set; } = "INR";
    public string CurrencySymbol { get; set; } = "₹";
    public string? TermsAndConditions { get; set; }
    public string? Declaration { get; set; }
    public string? BankName { get; set; }
    public string? AccountNumber { get; set; }
    public string? IfscCode { get; set; }
}

public sealed class Branch : BaseEntity
{
    public long CompanyId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsHeadOffice { get; set; }
    public string? Gstin { get; set; }
    public string StateCode { get; set; } = "32";
    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? City { get; set; }
    public string? PinCode { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public bool IsActive { get; set; } = true;

    public Company? Company { get; set; }
    public ICollection<Godown> Godowns { get; set; } = [];
}

public sealed class Godown : BaseEntity
{
    public long BranchId { get; set; }
    public long? ParentGodownId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string GodownType { get; set; } = "Main"; // Main | Retail | Production | Damaged | ColdStorage
    public string? Address { get; set; }
    public string? ContactPerson { get; set; }
    public string? ContactPhone { get; set; }
    public bool IsDefault { get; set; }
    public bool IsProductionStore { get; set; }
    public bool IsActive { get; set; } = true;

    public Branch? Branch { get; set; }
}

public sealed class FinancialYear : BaseEntity
{
    public string Code { get; set; } = string.Empty; // e.g., 2026-27
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public bool IsCurrent { get; set; }
    public bool IsClosed { get; set; }

    public FinancialYearSplitMode SplitMode { get; set; } = FinancialYearSplitMode.SplitPerFinancialYear;
    public DateOnly? CutoffDate { get; set; }
    public long? PreviousFinancialYearId { get; set; }
    public FyOpeningSyncStatus OpeningSyncStatus { get; set; } = FyOpeningSyncStatus.NotRequired;
    public DateTime? LastOpeningSyncAtUtc { get; set; }
    public decimal NetProfitTransferred { get; set; }
    public string? InvoicePrefixCode { get; set; }
}

public sealed class Role : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsSystemRole { get; set; }
}

public sealed class User : BaseEntity
{
    public string Username { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string PasswordSalt { get; set; } = string.Empty;
    public long RoleId { get; set; }
    public long? DefaultBranchId { get; set; }
    public long? DefaultGodownId { get; set; }
    public bool AllBranchAccess { get; set; }
    public bool IsActive { get; set; } = true;
    public string? RefreshTokenHash { get; set; }
    public DateTime? RefreshTokenExpiresAtUtc { get; set; }

    public Role? Role { get; set; }
    public ICollection<UserBranchAccess> BranchAccesses { get; set; } = [];
    public ICollection<UserMenuPermission> MenuPermissions { get; set; } = [];
}

/// <summary>
/// Normalized branch/godown access per user (replaces legacy CSV strings).
/// </summary>
public sealed class UserBranchAccess : BaseEntity
{
    public long UserId { get; set; }
    public long BranchId { get; set; }
    public long? GodownId { get; set; }

    public User? User { get; set; }
    public Branch? Branch { get; set; }
}

public sealed class UserMenuPermission : BaseEntity
{
    public long UserId { get; set; }
    public string MenuKey { get; set; } = string.Empty;
    public string ActionKey { get; set; } = string.Empty;
    public bool IsGranted { get; set; } = true;

    public User? User { get; set; }
}

/// <summary>
/// Hierarchical typed setting value entry (Company -> Branch -> Godown -> User -> Terminal).
/// </summary>
public sealed class SettingEntry : BaseEntity
{
    public string Key { get; set; } = string.Empty;
    public SettingScope Scope { get; set; } = SettingScope.Company;
    public long? BranchId { get; set; }
    public long? GodownId { get; set; }
    public long? UserId { get; set; }
    public long? TerminalId { get; set; }
    public string ValueJson { get; set; } = string.Empty;
    public int RowVersion { get; set; } = 1;
}
