using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Services;

/// <summary>
/// Atomic bill_type / DocumentType numbering service.
/// Replaces legacy string-slicing and prefix str_replace bugs in Sales_model/Purchase_model/Vouchers_model.
/// </summary>
public sealed class DocumentNumberingService : IDocumentNumberingService
{
    private readonly TenantDbContext _db;

    public DocumentNumberingService(TenantDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<DocumentTypeDto>> GetActiveDocumentTypesAsync(
        long? branchId,
        DocumentTransactionKind? kind,
        CancellationToken ct = default)
    {
        var query = _db.DocumentTypes
            .AsNoTracking()
            .Where(d => d.IsActive);

        if (branchId.HasValue)
            query = query.Where(d => d.BranchId == null || d.BranchId == branchId.Value);

        if (kind.HasValue)
            query = query.Where(d => d.TransactionKind == kind.Value);

        return await query
            .OrderByDescending(d => d.IsDefaultForBranch)
            .ThenBy(d => d.Name)
            .Select(d => new DocumentTypeDto(
                d.Id, d.Code, d.Name, d.RegionalName, d.TransactionKind, d.BranchId,
                d.Prefix, d.Separator, d.Suffix, d.PaddingLength, d.StartingNumber,
                d.PrintFormatCode, d.RateTier, d.IsPos, d.ResetPerFinancialYear,
                d.IsDefaultForBranch, d.IsActive))
            .ToListAsync(ct);
    }

    public async Task<IssuedDocumentNumberDto> IssueNextNumberAsync(
        long documentTypeId,
        long branchId,
        long financialYearId,
        CancellationToken ct = default)
    {
        var docType = await _db.DocumentTypes
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == documentTypeId && d.IsActive, ct)
            ?? throw new InvalidOperationException($"DocumentType '{documentTypeId}' is missing or inactive.");

        var fyResetSetting = await GetBoolSettingAsync("documents.resetNumbersPerFinancialYear", defaultVal: true, ct);
        var fyCodePrefixSetting = await GetBoolSettingAsync("documents.includeFyCodeInNumber", defaultVal: false, ct);

        var resetPerFy = fyResetSetting && docType.ResetPerFinancialYear;
        var effectiveFyId = resetPerFy ? financialYearId : 0;

        string? fyPrefix = null;
        if (resetPerFy && fyCodePrefixSetting && financialYearId > 0)
        {
            var fy = await _db.FinancialYears.AsNoTracking().FirstOrDefaultAsync(f => f.Id == financialYearId, ct);
            if (fy is not null)
                fyPrefix = string.IsNullOrWhiteSpace(fy.InvoicePrefixCode) ? fy.Code : fy.InvoicePrefixCode;
        }

        var strategy = _db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            if (_db.Database.IsRelational())
            {
                await using var tx = await _db.Database.BeginTransactionAsync(ct);
                var result = await AllocateSequenceInternalAsync(docType, branchId, effectiveFyId, fyPrefix, ct);
                await tx.CommitAsync(ct);
                return result;
            }

            return await AllocateSequenceInternalAsync(docType, branchId, effectiveFyId, fyPrefix, ct);
        });
    }

    private async Task<bool> GetBoolSettingAsync(string key, bool defaultVal, CancellationToken ct)
    {
        var raw = await _db.SettingEntries.AsNoTracking()
            .Where(s => s.Key == key && s.Scope == SettingScope.Company)
            .Select(s => s.ValueJson)
            .FirstOrDefaultAsync(ct);

        if (string.IsNullOrWhiteSpace(raw)) return defaultVal;
        return bool.TryParse(raw.Trim('"'), out var parsed) ? parsed : defaultVal;
    }

    private async Task<IssuedDocumentNumberDto> AllocateSequenceInternalAsync(
        DocumentType docType,
        long branchId,
        long effectiveFyId,
        string? fyPrefix,
        CancellationToken ct)
    {
        var seq = await _db.DocumentSequences.FirstOrDefaultAsync(
            s => s.DocumentTypeId == docType.Id && s.BranchId == branchId && s.FinancialYearId == effectiveFyId, ct);

        long nextNumber;
        if (seq is null)
        {
            nextNumber = Math.Max(1, docType.StartingNumber);
            seq = new DocumentSequence
            {
                DocumentTypeId = docType.Id,
                BranchId = branchId,
                FinancialYearId = effectiveFyId,
                LastIssuedNumber = nextNumber
            };
            _db.DocumentSequences.Add(seq);
        }
        else
        {
            nextNumber = seq.LastIssuedNumber + 1;
            seq.LastIssuedNumber = nextNumber;
        }

        await _db.SaveChangesAsync(ct);

        var padded = nextNumber.ToString().PadLeft(Math.Clamp(docType.PaddingLength, 1, 12), '0');
        var core = $"{docType.Prefix}{docType.Separator}{padded}{docType.Suffix}";
        var formatted = string.IsNullOrWhiteSpace(fyPrefix) ? core : $"{fyPrefix}/{core}";
        return new IssuedDocumentNumberDto(docType.Id, nextNumber, formatted);
    }
}
