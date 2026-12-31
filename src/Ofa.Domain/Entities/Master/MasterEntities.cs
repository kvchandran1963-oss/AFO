using Ofa.Domain.Common;
using Ofa.Domain.Enums;

namespace Ofa.Domain.Entities.Master;

/// <summary>
/// Master catalog tenant registry (isolated physical database per tenant).
/// </summary>
public sealed class Tenant : BaseEntity
{
    public string TenantKey { get; set; } = string.Empty;
    public string CompanyName { get; set; } = string.Empty;
    public string CountryCode { get; set; } = "IN";
    public string CurrencyCode { get; set; } = "INR";
    public string? AdminEmail { get; set; }
    public string? AdminPhone { get; set; }
    public TenantStatus Status { get; set; } = TenantStatus.Provisioning;
    public long EntitlementsVersion { get; set; } = 1;
    public long SettingsVersion { get; set; } = 1;
    public long MastersVersion { get; set; } = 1;
    public long? SoftwareVersionId { get; set; }

    public TenantDataStore? DataStore { get; set; }
    public ICollection<TenantSubscription> Subscriptions { get; set; } = [];
    public ICollection<TenantEntitlementOverride> Overrides { get; set; } = [];
    public ICollection<TenantSettingPolicy> SettingPolicies { get; set; } = [];
}

/// <summary>
/// Encrypted database connection coordinates for a tenant database.
/// </summary>
public sealed class TenantDataStore : BaseEntity
{
    public long TenantId { get; set; }
    public string Server { get; set; } = string.Empty;
    public int Port { get; set; } = 3306;
    public string DatabaseName { get; set; } = string.Empty;
    public string EncryptedUsername { get; set; } = string.Empty;
    public string EncryptedPassword { get; set; } = string.Empty;

    public Tenant? Tenant { get; set; }
}

public sealed class AppModule : BaseEntity
{
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<AppMenu> Menus { get; set; } = [];
}

public sealed class AppMenu : BaseEntity
{
    public long AppModuleId { get; set; }
    public long? ParentMenuId { get; set; }
    public string Key { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string RoutePath { get; set; } = string.Empty;
    public string? Icon { get; set; }
    public int SortOrder { get; set; }
    public bool IsVisible { get; set; } = true;

    public AppModule? AppModule { get; set; }
    public ICollection<AppMenuAction> Actions { get; set; } = [];
}

public sealed class AppMenuAction : BaseEntity
{
    public long AppMenuId { get; set; }
    public string ActionKey { get; set; } = string.Empty; // view, create, edit, delete, approve, print, export
    public string Label { get; set; } = string.Empty;

    public AppMenu? AppMenu { get; set; }
}

public sealed class Package : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public PackageKind Kind { get; set; } = PackageKind.BasePlan;
    public decimal MonthlyPrice { get; set; }
    public decimal YearlyPrice { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<PackageModule> Modules { get; set; } = [];
    public ICollection<PackageFeature> Features { get; set; } = [];
    public ICollection<PackageLimit> Limits { get; set; } = [];
}

public sealed class PackageModule : BaseEntity
{
    public long PackageId { get; set; }
    public long AppModuleId { get; set; }

    public Package? Package { get; set; }
    public AppModule? AppModule { get; set; }
}

public sealed class PackageFeature : BaseEntity
{
    public long PackageId { get; set; }
    public string FeatureKey { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;

    public Package? Package { get; set; }
}

public sealed class PackageLimit : BaseEntity
{
    public long PackageId { get; set; }
    public string LimitKey { get; set; } = string.Empty; // maxBranches, maxGodowns, maxUsers, maxTerminals
    public int MaxValue { get; set; }

    public Package? Package { get; set; }
}

public sealed class TenantSubscription : BaseEntity
{
    public long TenantId { get; set; }
    public long PackageId { get; set; }
    public DateTime StartsAtUtc { get; set; }
    public DateTime? EndsAtUtc { get; set; }
    public bool IsActive { get; set; } = true;

    public Tenant? Tenant { get; set; }
    public Package? Package { get; set; }
}

public sealed class TenantEntitlementOverride : BaseEntity
{
    public long TenantId { get; set; }
    public string OverrideType { get; set; } = string.Empty; // Module | Feature | Limit
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;

    public Tenant? Tenant { get; set; }
}

/// <summary>
/// SuperAdmin per-tenant setting allowlist & initial company default override.
/// When policies exist for a tenant, only settings with IsAllowed == true appear in the tenant's Settings Hub.
/// </summary>
public sealed class TenantSettingPolicy : BaseEntity
{
    public long TenantId { get; set; }
    public string SettingKey { get; set; } = string.Empty;
    public bool IsAllowed { get; set; } = true;
    public string? InitialValueJson { get; set; }

    public Tenant? Tenant { get; set; }
}

public sealed class ProvisioningJob : BaseEntity
{
    public long TenantId { get; set; }
    public ProvisioningState State { get; set; } = ProvisioningState.Pending;
    public string? CurrentStep { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime? StartedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
}

public sealed class SoftwareVersion : BaseEntity
{
    public string VersionCode { get; set; } = string.Empty;
    public string? ReleaseNotes { get; set; }
    public bool IsCurrent { get; set; }
}
