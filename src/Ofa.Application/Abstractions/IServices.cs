using Ofa.Application.DTOs;
using Ofa.Domain.Entities.Master;
using Ofa.Domain.Enums;

namespace Ofa.Application.Abstractions;

public interface ITenantContext
{
    string? TenantKey { get; }
    long? UserId { get; }
    long? BranchId { get; }
    long? GodownId { get; }
    bool IsSuperAdmin { get; }
}

public interface ITenantConnectionResolver
{
    Task<string?> ResolveConnectionStringAsync(string tenantKey, CancellationToken ct = default);
    void Invalidate(string tenantKey);
}

public interface ITenantProvisioningService
{
    Task<long> EnqueueTenantCreationAsync(CreateTenantRequest request, CancellationToken ct = default);
    Task<ProvisioningJobDto?> GetProvisioningStatusAsync(long tenantId, CancellationToken ct = default);
}

public interface IEntitlementsService
{
    Task<TenantEntitlementsDto> GetEntitlementsAsync(string tenantKey, CancellationToken ct = default);
    Task<bool> HasModuleAsync(string tenantKey, string moduleKey, CancellationToken ct = default);
    Task<bool> HasFeatureAsync(string tenantKey, string featureKey, CancellationToken ct = default);
    Task EnsureLimitAsync(string tenantKey, string limitKey, int currentCount, CancellationToken ct = default);
    void Invalidate(string tenantKey);
}

public interface ISettingsService
{
    Task<ResolvedSettingsResponse> GetResolvedSettingsAsync(SettingScopeContext scopeContext, CancellationToken ct = default);
    Task<ResolvedSettingDto> GetSettingAsync(string key, SettingScopeContext scopeContext, CancellationToken ct = default);
    Task SaveSettingsAsync(SaveSettingsRequest request, long updatedByUserId, CancellationToken ct = default);
}

public interface IDocumentNumberingService
{
    Task<IReadOnlyList<DocumentTypeDto>> GetActiveDocumentTypesAsync(long? branchId, DocumentTransactionKind? kind, CancellationToken ct = default);
    Task<IssuedDocumentNumberDto> IssueNextNumberAsync(long documentTypeId, long branchId, long financialYearId, CancellationToken ct = default);
}

public interface IBranchSyncEngine
{
    Task<IReadOnlyList<BranchSyncDispatchResult>> EvaluateAndDispatchAsync(BranchSyncInput input, CancellationToken ct = default);
}

public interface IBarcodeService
{
    Task<string> GenerateNextBarcodeAsync(long? branchId, long? categoryId, CancellationToken ct = default);
    Task<BarcodeBatchDto> CreatePrintBatchAsync(CreateBarcodeBatchRequest request, long userId, CancellationToken ct = default);
}

public interface IGstComplianceService
{
    Task<EInvoicePayloadPreview> BuildEInvoicePayloadAsync(GenerateEInvoiceRequest request, CancellationToken ct = default);
    Task<EWayBillPayloadPreview> BuildEWayBillPayloadAsync(GenerateEWayBillRequest request, CancellationToken ct = default);
    Task<GstComplianceConfigSummaryDto?> GetConfigSummaryAsync(long? branchId, CancellationToken ct = default);
    Task<GstComplianceConfigSummaryDto> SaveConfigAsync(SaveGstConfigRequest request, long userId, CancellationToken ct = default);
    Task<EInvoiceStatusResultDto> GenerateEInvoiceFromSalesAsync(long salesInvoiceId, EInvoiceSupplyType supplyType, long userId, CancellationToken ct = default);
    Task<Gstr1SummaryDto> GetGstr1SummaryAsync(long? branchId, DateOnly fromDate, DateOnly toDate, CancellationToken ct = default);
    Task<Gstr2bMatchReportDto> MatchGstr2bAsync(Gstr2bMatchRequest request, CancellationToken ct = default);
}
