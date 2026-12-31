using Ofa.Domain.Entities.Tenant;

namespace Ofa.Application.DTOs;

public sealed record OpenTokenRequest(
    long BranchId,
    string? TokenCode,
    TokenCaptureMethod CaptureMethod,
    long? CustomerId,
    string? CustomerName,
    string? CustomerPhone,
    string? RfidBasketCode);

public sealed record AddTokenFloorItemsRequest(
    long BranchId,
    string FloorCode,
    string FloorName,
    long GodownId,
    long? CounterTerminalId,
    IReadOnlyList<AddTokenLineInput> Items);

public sealed record AddTokenLineInput(
    long ItemId,
    decimal Quantity,
    decimal? OverridePrice = null,
    decimal DiscountPercent = 0m,
    string? BatchNo = null,
    long? ColourId = null,
    long? SizeId = null,
    long? DesignId = null,
    string? ClientCorrelationId = null);

public sealed record TokenFloorSummaryDto(
    string FloorCode,
    string FloorName,
    int LineCount,
    decimal TotalQuantity,
    decimal FloorEstimatedAmount);

public sealed record TokenLineViewDto(
    long LineId,
    string FloorCode,
    string FloorName,
    long GodownId,
    long ItemId,
    string ItemName,
    decimal Quantity,
    decimal BilledQuantity,
    decimal RemainingQuantity,
    decimal UnitPrice,
    decimal DiscountPercent,
    decimal EstimatedLineAmount);

public sealed record ConsolidatedTokenViewDto(
    long TokenId,
    string TokenCode,
    TokenCaptureMethod CaptureMethod,
    ShoppingTokenStatus Status,
    string? CustomerName,
    string? CustomerPhone,
    decimal GrandRemainingTotal,
    IReadOnlyList<TokenFloorSummaryDto> FloorSummaries,
    IReadOnlyList<TokenLineViewDto> Lines);

public sealed record TokenMergeCheckoutRequest(
    long BranchId,
    long DocumentTypeId,
    long FinancialYearId,
    long CustomerId,
    long DefaultGodownId,
    string PaymentMode,
    decimal OtherCharges = 0m,
    decimal RoundOff = 0m,
    string? Narration = null);

public sealed record TokenSplitGroupInput(
    string BillLabel,
    long CustomerId,
    string PaymentMode,
    IReadOnlyList<string>? FloorCodes = null,
    IReadOnlyList<TokenSplitLineSelection>? LineSelections = null);

public sealed record TokenSplitLineSelection(long TokenLineId, decimal QuantityToBill);

public sealed record TokenSplitCheckoutRequest(
    long BranchId,
    long DocumentTypeId,
    long FinancialYearId,
    long DefaultGodownId,
    IReadOnlyList<TokenSplitGroupInput> Splits);

public sealed record CreateStockTransferRequest(
    long SourceBranchId,
    long DocumentTypeId,
    long FinancialYearId,
    DateOnly TransferDate,
    long SourceGodownId,
    long TargetBranchId,
    long TargetGodownId,
    string? Notes,
    IReadOnlyList<StockTransferLineInput> Lines);

public sealed record StockTransferLineInput(long ItemId, string? BatchNo, decimal Quantity, decimal TransferRate);

public sealed record CreateBomRequest(
    string Code,
    string Name,
    long FinishedItemId,
    decimal StandardOutputQty,
    IReadOnlyList<BomMaterialInput> Materials,
    IReadOnlyList<BomOverheadInput>? Overheads = null);

public sealed record BomMaterialInput(long RawItemId, decimal Quantity, decimal WastagePercent = 0m);
public sealed record BomOverheadInput(long ExpenseLedgerId, decimal Amount);

public sealed record CreateProductionEntryRequest(
    long BranchId,
    long DocumentTypeId,
    long FinancialYearId,
    long BillOfMaterialId,
    DateOnly ProductionDate,
    long RawMaterialGodownId,
    long FinishedGoodsGodownId,
    decimal ProducedQuantity,
    string? OutputBatchNo);
