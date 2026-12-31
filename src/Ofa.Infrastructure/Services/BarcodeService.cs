using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Domain.Entities.Tenant;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Services;

/// <summary>
/// Unified barcode generator & print batch builder for Item Master and Purchase Invoice/GRN lines.
/// Replaces broken legacy PHP print_r() corruption, hardcoded client names, and sid=0 bugs.
/// </summary>
public sealed class BarcodeService : IBarcodeService
{
    private readonly TenantDbContext _db;

    public BarcodeService(TenantDbContext db)
    {
        _db = db;
    }

    public async Task<string> GenerateNextBarcodeAsync(long? branchId, long? categoryId, CancellationToken ct = default)
    {
        var seq = await ResolveSequenceAsync(branchId, categoryId, ct);

        if (seq is null)
        {
            seq = new BarcodeSequence
            {
                BranchId = branchId,
                CategoryId = categoryId,
                Prefix = categoryId.HasValue ? $"C{categoryId.Value}" : "OFA",
                Symbology = "CODE128",
                LastIssuedNumber = 1,
                ZeroPadding = 6
            };
            _db.BarcodeSequences.Add(seq);
        }
        else
        {
            seq.LastIssuedNumber += 1;
        }

        await _db.SaveChangesAsync(ct);
        return FormatBarcodeValue(seq.Prefix, seq.Symbology, seq.LastIssuedNumber, seq.ZeroPadding);
    }

    public static string FormatBarcodeValue(string prefix, string symbology, long seqNo, int zeroPadding)
    {
        var normSym = (symbology ?? "CODE128").Trim().ToUpperInvariant();
        if (normSym == "EAN13")
        {
            // Keep only digits from prefix (fallback "890" India GS1-like internal prefix for POS)
            var digitsPrefix = new string(prefix.Where(char.IsDigit).ToArray());
            if (string.IsNullOrEmpty(digitsPrefix)) digitsPrefix = "890";
            var pad = Math.Max(4, 12 - digitsPrefix.Length);
            var body12 = (digitsPrefix + seqNo.ToString().PadLeft(pad, '0'));
            body12 = body12.Length > 12 ? body12[^12..] : body12.PadLeft(12, '0');
            return body12 + ComputeEan13CheckDigit(body12);
        }

        if (normSym == "CODE39")
        {
            var clean = new string(prefix.ToUpperInvariant().Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray());
            if (string.IsNullOrEmpty(clean)) clean = "OFA";
            return $"{clean}{seqNo.ToString().PadLeft(Math.Clamp(zeroPadding, 4, 10), '0')}";
        }

        return $"{prefix}{seqNo.ToString().PadLeft(Math.Clamp(zeroPadding, 4, 10), '0')}";
    }

    private static int ComputeEan13CheckDigit(string digits12)
    {
        int sum = 0;
        for (int i = 0; i < 12; i++)
        {
            int d = digits12[i] - '0';
            sum += (i % 2 == 0) ? d : d * 3;
        }
        return (10 - (sum % 10)) % 10;
    }

    private async Task<BarcodeSequence?> ResolveSequenceAsync(long? branchId, long? categoryId, CancellationToken ct)
    {
        var exact = await _db.BarcodeSequences.FirstOrDefaultAsync(
            s => s.BranchId == branchId && s.CategoryId == categoryId, ct);
        if (exact is not null) return exact;

        if (categoryId.HasValue)
        {
            var catSeq = await _db.BarcodeSequences.FirstOrDefaultAsync(
                s => s.CategoryId == categoryId && s.BranchId == null, ct);
            if (catSeq is not null) return catSeq;
        }

        if (branchId.HasValue)
        {
            return await _db.BarcodeSequences.FirstOrDefaultAsync(
                s => s.BranchId == branchId && s.CategoryId == null, ct);
        }

        return null;
    }

    public async Task<BarcodeBatchDto> CreatePrintBatchAsync(
        CreateBarcodeBatchRequest request,
        long userId,
        CancellationToken ct = default)
    {
        if (request.Lines.Count == 0)
            throw new InvalidOperationException("At least one barcode line item is required.");

        var template = request.BarcodeTemplateId.HasValue
            ? await _db.BarcodeTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.BarcodeTemplateId.Value, ct)
            : await _db.BarcodeTemplates.AsNoTracking().OrderByDescending(t => t.IsDefault).FirstOrDefaultAsync(ct);

        var templateId = template?.Id ?? 0;

        var batch = new BarcodePrintBatch
        {
            BranchId = request.BranchId,
            SourceType = request.SourceType,
            SourceDocumentId = request.SourceDocumentId,
            BarcodeTemplateId = templateId,
            BatchNumber = $"BC-{DateTime.UtcNow:yyyyMMddHHmmss}",
            TotalLabels = request.Lines.Sum(l => Math.Max(0, l.Quantity)),
            CreatedByUserId = userId
        };

        foreach (var line in request.Lines.Where(l => l.Quantity > 0))
        {
            var seq = await ResolveSequenceAsync(request.BranchId, line.CategoryId, ct);
            var resolvedSymbology = !string.IsNullOrWhiteSpace(line.Symbology)
                ? line.Symbology.Trim().ToUpperInvariant()
                : (!string.IsNullOrWhiteSpace(seq?.Symbology) ? seq.Symbology : (template?.Symbology ?? "CODE128"));

            var code = !string.IsNullOrWhiteSpace(line.ExistingBarcode)
                ? line.ExistingBarcode.Trim()
                : await GenerateNextBarcodeAsync(request.BranchId, line.CategoryId, ct);

            batch.Items.Add(new BarcodePrintItem
            {
                ItemId = line.ItemId,
                ItemCode = line.ItemCode,
                ItemName = line.ItemName,
                BarcodeValue = code,
                Symbology = resolvedSymbology,
                BatchNo = line.BatchNo,
                ExpiryDate = line.ExpiryDate,
                Mrp = line.Mrp,
                SalesRate = line.SalesRate,
                Quantity = line.Quantity
            });
        }

        _db.BarcodePrintBatches.Add(batch);
        await _db.SaveChangesAsync(ct);

        return new BarcodeBatchDto(
            batch.Id,
            batch.BatchNumber,
            batch.SourceType,
            batch.TotalLabels,
            batch.Items.Select(i => new BarcodeBatchLineDto(
                i.ItemId, i.ItemCode, i.ItemName, i.BarcodeValue,
                i.BatchNo, i.ExpiryDate, i.Mrp, i.SalesRate, i.Quantity, i.Symbology)).ToList(),
            batch.BarcodeTemplateId);
    }
}
