using Ofa.Application.DTOs;
using Ofa.Domain.Entities.Tenant;

namespace Ofa.Application.Abstractions;

public sealed record CreateQuotationRequest(
    long BranchId,
    long DocumentTypeId,
    long FinancialYearId,
    DateOnly QuotationDate,
    DateOnly? ValidUntilDate,
    long CustomerId,
    long GodownId,
    string? Notes,
    IReadOnlyList<SalesOrderLineInput> Lines,
    decimal BillDiscountPercent = 0m,
    decimal GlobalDiscountPercent = 0m,
    decimal OtherCharges = 0m,
    decimal CoolieAmount = 0m,
    decimal FreightAmount = 0m,
    string? BillingName = null,
    string? CustomerPhone = null,
    string SupplyType = "B2C",
    string TaxMode = "Excluded",
    string PriceTier = "SalesRate",
    string PaymentMode = "Credit",
    long? TransporterId = null,
    long? CostCentreId = null,
    long? AgentId = null,
    long? SalesmanId = null,
    long? AreaId = null,
    long? RouteId = null,
    string? ReferenceNumber = null,
    string? VehicleNumber = null,
    string? TransportMode = null,
    string? ShippingName = null,
    string? ShippingAddress = null,
    string? ShippingGstin = null,
    string? ShippingStateCode = null,
    string? PaymentTerms = null,
    IReadOnlyList<SalesAdditionalLedgerInput>? AdditionalLedgers = null);

public sealed record CreateDeliveryNoteRequest(
    long BranchId,
    long DocumentTypeId,
    long FinancialYearId,
    DateOnly DeliveryDate,
    long CustomerId,
    long GodownId,
    long? TransporterId,
    string? VehicleNumber,
    string? DeliverySiteAddress,
    string? Remarks,
    IReadOnlyList<DeliveryNoteLineInput> Lines);

public sealed record DeliveryNoteLineInput(long ItemId, string? BatchNo, decimal Quantity, decimal UnitRate);

public sealed record CreateLoadsheetRequest(
    long BranchId,
    DateOnly DispatchDate,
    string? RouteName,
    string? DriverName,
    string? VehicleNumber,
    long? TransporterId,
    IReadOnlyList<LoadsheetInvoiceInput> Invoices);

public sealed record LoadsheetInvoiceInput(long SalesInvoiceId, int PackageCount, string? DeliveryRemarks);

public sealed record CreateJobCardRequest(
    long BranchId,
    DateOnly ScheduledDate,
    long BillOfMaterialId,
    long? ProcessTypeId,
    long? GradeId,
    decimal PlannedQuantity,
    string? AssignedWorkerName,
    string? Notes);

public sealed record AdvanceJobCardStageRequest(
    string StageName,
    string Status,
    decimal CompletedQuantity,
    decimal WastageQuantity);

public sealed record CreateMaterialIssueRequest(
    long BranchId,
    long DocumentTypeId,
    long FinancialYearId,
    DateOnly IssueDate,
    long FromGodownId,
    long? JobCardId,
    string? IssuedToDepartment,
    string? Remarks,
    IReadOnlyList<MaterialIssueLineInput> Lines);

public sealed record MaterialIssueLineInput(long RawItemId, string? BatchNo, decimal IssuedQuantity);

public sealed record UpsertPriceListRequest(
    long? Id,
    string Code,
    string Name,
    string ScopeType,
    long? CustomerId,
    long? CategoryId,
    DateOnly? ValidFrom,
    DateOnly? ValidTo,
    IReadOnlyList<PriceListItemInput> Items);

public sealed record PriceListItemInput(long ItemId, decimal MinimumQuantity, decimal Rate, decimal DiscountPercent);

public sealed record ResolvedItemPriceDto(
    long ItemId,
    decimal EffectiveUnitRate,
    decimal DiscountPercent,
    decimal BaseUnitsPerSelectedUnit,
    string RateSource);

public sealed record CreateKitBundleRequest(
    string Code,
    string Name,
    decimal BundleSalesRate,
    long? TaxMasterId,
    bool AutoDeductComponentsOnSale,
    IReadOnlyList<KitBundleComponentInput> Components);

public sealed record KitBundleComponentInput(long ComponentItemId, decimal QuantityPerKit);

public interface ICommercialAndProductionExtrasService
{
    Task<SalesQuotation> CreateQuotationAsync(CreateQuotationRequest request, long userId, CancellationToken ct = default);
    Task<SalesInvoice> ConvertQuotationToSalesAsync(long quotationId, long documentTypeId, long financialYearId, string paymentMode, long userId, CancellationToken ct = default);

    Task<DeliveryNote> CreateDeliveryNoteAsync(CreateDeliveryNoteRequest request, long userId, CancellationToken ct = default);
    Task<Loadsheet> CreateLoadsheetAsync(CreateLoadsheetRequest request, long userId, CancellationToken ct = default);

    Task<ProductionJobCard> CreateJobCardAsync(CreateJobCardRequest request, long userId, CancellationToken ct = default);
    Task<ProductionJobCard> AdvanceJobCardAsync(long jobCardId, AdvanceJobCardStageRequest request, CancellationToken ct = default);
    Task<MaterialIssue> IssueMaterialsAsync(CreateMaterialIssueRequest request, long userId, CancellationToken ct = default);

    Task<PriceList> UpsertPriceListAsync(UpsertPriceListRequest request, CancellationToken ct = default);
    Task<ResolvedItemPriceDto> ResolveEffectivePriceAsync(long itemId, long? customerId, decimal quantity, long? secondaryUnitId, DateOnly asOfDate, CancellationToken ct = default);

    Task<KitBundle> CreateKitBundleAsync(CreateKitBundleRequest request, CancellationToken ct = default);
    Task<int> DeductKitComponentsAsync(long kitBundleId, long branchId, long godownId, long financialYearId, decimal kitQuantity, DateOnly date, string referenceNo, long userId, CancellationToken ct = default);
}
