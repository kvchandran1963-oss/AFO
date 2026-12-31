using Ofa.Application.DTOs;

namespace Ofa.Application.Abstractions;

public interface IPdfPurchaseParserService
{
    Task<ParsedPurchasePdfResponse> ParsePurchasePdfAsync(Stream pdfStream, string fileName, CancellationToken ct = default);
}
