namespace Ofa.Application.DTOs;

public sealed record ParsedPdfCandidateItemDto(
    long Id,
    string Code,
    string Name,
    string? Barcode,
    string? HsnCode,
    decimal PurchaseRate,
    decimal SalesRate,
    decimal Mrp,
    decimal GstPercent,
    int Score,
    string MatchReason);

public sealed record ParsedPdfCandidateSupplierDto(
    long Id,
    string Code,
    string Name,
    string? Gstin,
    string StateCode,
    int Score,
    string MatchReason);

public sealed record ParsedPdfPurchaseLineDto(
    int LineNumber,
    string RawLine,
    string ExtractedName,
    string? ExtractedCode,
    string? ExtractedBarcode,
    string? HsnCode,
    string? BatchNo,
    decimal Quantity,
    decimal FreeQuantity,
    decimal PurchaseRate,
    decimal DiscountPercent,
    decimal Mrp,
    decimal GstPercent,
    decimal LineAmount,
    long? MatchedItemId,
    string? MatchedItemCode,
    string? MatchedItemName,
    string MatchConfidence,
    int MatchScore,
    IReadOnlyList<ParsedPdfCandidateItemDto> Candidates);

public sealed record ParsedPurchasePdfResponse(
    string FileName,
    int PageCount,
    bool IsScannedOrEmpty,
    string? WarningMessage,
    long? SupplierId,
    string? SupplierName,
    string? ExtractedSupplierName,
    string? ExtractedSupplierGstin,
    string? SupplierInvoiceNo,
    DateOnly? BillDate,
    bool? IsInterstate,
    decimal? ExtractedSubTotal,
    decimal? ExtractedTaxTotal,
    decimal? ExtractedGrandTotal,
    IReadOnlyList<ParsedPdfCandidateSupplierDto> SupplierCandidates,
    IReadOnlyList<ParsedPdfPurchaseLineDto> Lines,
    IReadOnlyList<string> RawTextLines);
