using Ofa.Domain.Enums;

namespace Ofa.Application.DTOs;

public sealed record SettingScopeContext(
    long? BranchId = null,
    long? GodownId = null,
    long? UserId = null,
    long? TerminalId = null);

public sealed record ResolvedSettingDto(
    string Key,
    string Section,
    string Group,
    SettingDataType DataType,
    string Icon,
    string Label,
    string LabelMl,
    string Description,
    string DescriptionMl,
    object? Value,
    SettingScope? ResolvedFromScope,
    bool IsOverridden,
    string? LegacyPhpKey,
    IReadOnlyList<string>? Options,
    IReadOnlyList<SettingScope> AllowedScopes,
    decimal? Min = null,
    decimal? Max = null,
    string? RequiredModule = null,
    bool LockAfterFirstPosting = false);

public sealed record ResolvedSettingsResponse(
    long SettingsVersion,
    IReadOnlyList<ResolvedSettingDto> Settings);

public sealed record SaveSettingItem(string Key, object? Value);

public sealed record SaveSettingsRequest(
    SettingScope Scope,
    long? BranchId,
    long? GodownId,
    long? UserId,
    long? TerminalId,
    IReadOnlyList<SaveSettingItem> Items);

public sealed record DocumentTypeDto(
    long Id,
    string Code,
    string Name,
    string? RegionalName,
    DocumentTransactionKind TransactionKind,
    long? BranchId,
    string Prefix,
    string Separator,
    string Suffix,
    int PaddingLength,
    int StartingNumber,
    string? PrintFormatCode,
    string? RateTier,
    bool IsPos,
    bool ResetPerFinancialYear,
    bool IsDefaultForBranch,
    bool IsActive);

public sealed record UpsertDocumentTypeRequest(
    long? Id,
    string Code,
    string Name,
    string? RegionalName,
    DocumentTransactionKind TransactionKind,
    long? BranchId,
    long? DefaultGodownId,
    long? DefaultCashLedgerId,
    long? DefaultBankLedgerId,
    string Prefix,
    string Separator,
    string Suffix,
    int PaddingLength,
    int StartingNumber,
    string? PrintFormatCode,
    string? RateTier,
    bool IsPos,
    bool ResetPerFinancialYear,
    bool IsDefaultForBranch,
    bool IsActive);

public sealed record IssuedDocumentNumberDto(
    long DocumentTypeId,
    long SequenceNumber,
    string FormattedNumber);

public sealed record BranchSyncInput(
    long SourceBranchId,
    long SourceRecordId,
    long? OriginRecordId,
    BranchSyncEntityType EntityType,
    long? ItemId,
    long? CategoryId,
    long? ItemTypeId,
    long? BrandId,
    decimal PurchaseRate,
    decimal SalesRate,
    decimal LandingCost,
    decimal Mrp,
    int Precision = 2);

public sealed record BranchSyncDispatchResult(
    long RuleId,
    string RuleName,
    long TargetBranchId,
    string Outcome, // Synced | SkippedByFilter | SkippedByOverride | SkippedLoopGuard
    decimal AppliedRatePercent,
    decimal TargetPurchaseRate,
    decimal TargetSalesRate,
    decimal TargetLandingCost,
    decimal TargetMrp,
    string Reason);

public sealed record CreateBarcodeBatchRequest(
    long BranchId,
    BarcodeSourceType SourceType,
    long? SourceDocumentId,
    long? BarcodeTemplateId,
    IReadOnlyList<BarcodeBatchLineInput> Lines);

public sealed record BarcodeBatchLineInput(
    long ItemId,
    string ItemCode,
    string ItemName,
    string? ExistingBarcode,
    long? CategoryId,
    string? BatchNo,
    DateOnly? ExpiryDate,
    decimal Mrp,
    decimal SalesRate,
    int Quantity,
    string? Symbology = null);

public sealed record BarcodeBatchDto(
    long Id,
    string BatchNumber,
    BarcodeSourceType SourceType,
    int TotalLabels,
    IReadOnlyList<BarcodeBatchLineDto> Lines,
    long? BarcodeTemplateId = null);

public sealed record BarcodeBatchLineDto(
    long ItemId,
    string ItemCode,
    string ItemName,
    string BarcodeValue,
    string? BatchNo,
    DateOnly? ExpiryDate,
    decimal Mrp,
    decimal SalesRate,
    int Quantity,
    string Symbology = "CODE128");

public sealed record UpsertBarcodeTemplateRequest(
    long? Id,
    string Code,
    string Name,
    string Symbology,
    int LabelsPerRow,
    decimal WidthMm,
    decimal HeightMm,
    string LayoutConfigJson,
    bool IsDefault);

public sealed record UpsertBarcodeSequenceRequest(
    long? Id,
    long? BranchId,
    long? CategoryId,
    string Prefix,
    string Symbology,
    long? LastIssuedNumber,
    int ZeroPadding);

public sealed record UpsertPrintTemplateRequest(
    long? Id,
    long? BranchId,
    string Code,
    string Name,
    string DocumentKind,
    string PaperSize,
    string Orientation,
    string LayoutStyle,
    string AccentColor,
    int FontSizePx,
    string LayoutConfigJson,
    bool IsDefault,
    bool IsActive);

public sealed record GenerateEInvoiceRequest(
    long BranchId,
    long SourceDocumentId,
    string DocumentNumber,
    DateOnly DocumentDate,
    EInvoiceSupplyType SupplyType,
    string SellerGstin,
    string SellerLegalName,
    string SellerAddress1,
    string? SellerAddress2,
    string SellerCity,
    string SellerPin,
    string SellerStateCode,
    string? BuyerGstin,
    string BuyerLegalName,
    string BuyerAddress1,
    string? BuyerAddress2,
    string BuyerCity,
    string BuyerPin,
    string BuyerStateCode,
    IReadOnlyList<GstLineItemInput> Lines,
    decimal OtherCharges = 0m,
    decimal RoundOff = 0m);

public sealed record GstLineItemInput(
    string ItemName,
    string HsnCode,
    string UnitCode,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    decimal GstPercent,
    decimal CgstAmount,
    decimal SgstAmount,
    decimal IgstAmount,
    decimal CessAmount,
    decimal NonAdvolCessAmount);

public sealed record EInvoicePayloadPreview(
    string Version,
    string SupplyTypeCode,
    decimal TotalAssessableValue,
    decimal TotalInvoiceValue,
    object NicPayload);

public sealed record GenerateEWayBillRequest(
    long BranchId,
    string SourceKind,
    long SourceDocumentId,
    string DocumentNumber,
    DateOnly DocumentDate,
    string FromGstin,
    string FromTradeName,
    string FromStateCode,
    string FromPin,
    string ToGstinOrUrp,
    string ToTradeName,
    string ToStateCode,
    string ToPin,
    EWayTransportMode TransportMode,
    int DistanceKm,
    string? TransporterId,
    string? TransporterName,
    string? VehicleNumber,
    string? VehicleType,
    IReadOnlyList<GstLineItemInput> Lines);

public sealed record EWayBillPayloadPreview(
    string SupplyType,
    decimal TotalInvoiceValue,
    object NicEwbPayload);

public sealed record SaveGstConfigRequest(
    long? BranchId,
    string GspProvider,
    string Environment,
    string Gstin,
    string? ApiKey,
    string? ApiSecret,
    string? PortalUsername,
    string? PortalPassword,
    bool IsActive);

public sealed record GstComplianceConfigSummaryDto(
    long Id,
    long? BranchId,
    string GspProvider,
    string Environment,
    string Gstin,
    bool HasApiKey,
    string? MaskedApiKey,
    bool HasApiSecret,
    bool HasPortalCredentials,
    string? MaskedUsername,
    bool IsActive);

public sealed record GstPermissionStatusDto(
    bool EInvoiceEntitled,
    bool EWayEntitled,
    bool EInvoiceSettingEnabled,
    bool EWaySettingEnabled,
    bool CanConfigureKeys,
    bool CanGenerateIrn,
    bool CanView,
    GstComplianceConfigSummaryDto? Config);

public sealed record EInvoiceStatusResultDto(
    long Id,
    long SourceDocumentId,
    string SourceDocumentNumber,
    EInvoiceSupplyType SupplyType,
    string Status,
    string? Irn,
    string? AckNumber,
    DateTime? AckDateUtc,
    string? SignedQrCode,
    string? RequestPayloadJson);

public sealed record Gstr1HsnRowDto(
    string HsnCode,
    decimal TotalQuantity,
    decimal TaxableValue,
    decimal CgstAmount,
    decimal SgstAmount,
    decimal IgstAmount,
    decimal CessAmount,
    decimal TotalValue);

public sealed record Gstr1InvoiceRowDto(
    long SalesInvoiceId,
    string InvoiceNumber,
    DateOnly InvoiceDate,
    string CustomerName,
    string? CustomerGstin,
    string CustomerStateCode,
    decimal TaxableValue,
    decimal TaxAmount,
    decimal CessAmount,
    decimal GrandTotal,
    string? Irn);

public sealed record Gstr1SummaryDto(
    DateOnly FromDate,
    DateOnly ToDate,
    int B2BCount,
    decimal B2BTotal,
    int B2CCount,
    decimal B2CTotal,
    int CdnrCount,
    decimal CdnrTotal,
    decimal TotalTaxable,
    decimal TotalCgst,
    decimal TotalSgst,
    decimal TotalIgst,
    decimal TotalCess,
    decimal TotalCigaretteCess,
    IReadOnlyList<Gstr1InvoiceRowDto> B2BInvoices,
    IReadOnlyList<Gstr1InvoiceRowDto> B2CInvoices,
    IReadOnlyList<Gstr1InvoiceRowDto> CdnrInvoices,
    IReadOnlyList<Gstr1HsnRowDto> HsnSummary);
