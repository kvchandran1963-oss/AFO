using Ofa.Domain.Enums;

namespace Ofa.Application.DTOs;

public sealed record LoginRequest(string TenantKey, string Username, string Password);

public sealed record AuthSessionDto(
    string AccessToken,
    DateTime AccessTokenExpiresAtUtc,
    string RefreshToken,
    string TenantKey,
    bool IsSuperAdmin,
    long UserId,
    string Username,
    string FullName,
    string RoleCode,
    long? DefaultBranchId,
    long? DefaultGodownId,
    IReadOnlyList<BranchSummaryDto> AccessibleBranches);

public sealed record BranchSummaryDto(long Id, string Code, string Name, bool IsHeadOffice, string StateCode);

public sealed record CreateTenantRequest(
    string TenantKey,
    string CompanyName,
    string CountryCode,
    string CurrencyCode,
    string AdminUsername,
    string AdminFullName,
    string AdminEmail,
    string AdminPassword,
    long PackageId,
    string? DatabaseName = null,
    IReadOnlyList<string>? AllowedSettingKeys = null,
    IReadOnlyDictionary<string, object?>? InitialSettingValues = null);

public sealed record TenantDto(
    long Id,
    string TenantKey,
    string CompanyName,
    string CountryCode,
    string CurrencyCode,
    TenantStatus Status,
    long EntitlementsVersion,
    long SettingsVersion,
    DateTime CreatedAtUtc,
    long? PackageId = null,
    string? PackageCode = null,
    string? PackageName = null);

public sealed record ChangeTenantPackageRequest(
    long PackageId,
    bool ApplyPackageSettings = true);

public sealed record ProvisioningJobDto(
    long TenantId,
    ProvisioningState State,
    string? CurrentStep,
    string? ErrorMessage,
    DateTime? StartedAtUtc,
    DateTime? CompletedAtUtc);

public sealed record CreatePackageRequest(
    string Code,
    string Name,
    string? Description,
    PackageKind Kind,
    decimal MonthlyPrice,
    decimal YearlyPrice,
    IReadOnlyList<string> ModuleKeys,
    IReadOnlyList<string> FeatureKeys,
    IReadOnlyDictionary<string, int> Limits,
    IReadOnlyList<string>? AllowedSettingKeys = null,
    IReadOnlyDictionary<string, object?>? InitialSettingValues = null);

public sealed record UpdatePackageRequest(
    string Name,
    string? Description,
    PackageKind Kind,
    decimal MonthlyPrice,
    decimal YearlyPrice,
    bool IsActive,
    IReadOnlyList<string> ModuleKeys,
    IReadOnlyList<string> FeatureKeys,
    IReadOnlyDictionary<string, int> Limits,
    IReadOnlyList<string>? AllowedSettingKeys = null,
    IReadOnlyDictionary<string, object?>? InitialSettingValues = null,
    bool SyncSubscribedTenants = true);

public sealed record PackageDto(
    long Id,
    string Code,
    string Name,
    string? Description,
    PackageKind Kind,
    decimal MonthlyPrice,
    decimal YearlyPrice,
    bool IsActive,
    IReadOnlyList<string> ModuleKeys,
    IReadOnlyList<string> FeatureKeys,
    IReadOnlyDictionary<string, int> Limits,
    IReadOnlyList<string>? AllowedSettingKeys = null,
    IReadOnlyDictionary<string, object?>? InitialSettingValues = null);

public sealed record TenantEntitlementsDto(
    string TenantKey,
    long EntitlementsVersion,
    IReadOnlySet<string> Modules,
    IReadOnlySet<string> Features,
    IReadOnlyDictionary<string, int> Limits);

public sealed record SettingCatalogueItemDto(
    string Key,
    string Section,
    string Group,
    SettingDataType DataType,
    string Icon,
    string Label,
    string LabelMl,
    string Description,
    string DescriptionMl,
    object? DefaultValue,
    IReadOnlyList<SettingScope> AllowedScopes,
    IReadOnlyList<string>? Options,
    decimal? Min,
    decimal? Max,
    string? RequiredModule,
    string? LegacyPhpKey);

public sealed record TenantSettingPolicyItemDto(
    string SettingKey,
    bool IsAllowed,
    object? InitialValue);

public sealed record UpdateTenantSettingPoliciesRequest(
    IReadOnlyList<TenantSettingPolicyItemDto> Policies);
