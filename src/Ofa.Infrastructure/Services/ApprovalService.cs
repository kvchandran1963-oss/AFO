using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Services;

public sealed class ApprovalService : IApprovalService
{
    private readonly TenantDbContext _db;
    private readonly IClock _clock;

    public ApprovalService(TenantDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<DocumentApprovalStatus> EvaluateAndTrackAsync(
        DocumentTransactionKind kind,
        long branchId,
        long documentId,
        string documentNumber,
        decimal amount,
        CancellationToken ct = default)
    {
        // Branch-specific rule takes precedence over company-wide rule (BranchId == null)
        var rule = await _db.ApprovalRules
            .AsNoTracking()
            .Where(r => r.IsActive && r.TransactionKind == kind && (r.BranchId == branchId || r.BranchId == null))
            .OrderByDescending(r => r.BranchId.HasValue)
            .FirstOrDefaultAsync(ct);

        if (rule is null || !rule.IsApprovalRequired)
            return DocumentApprovalStatus.NotRequired;

        if (rule.AutoApproveBelowAmount > 0m && amount < rule.AutoApproveBelowAmount)
            return DocumentApprovalStatus.Approved;

        _db.ApprovalRecords.Add(new ApprovalRecord
        {
            TransactionKind = kind,
            DocumentId = documentId,
            DocumentNumber = documentNumber,
            BranchId = branchId,
            DocumentAmount = amount,
            Level = 1,
            Status = DocumentApprovalStatus.PendingApproval
        });

        await _db.SaveChangesAsync(ct);
        return DocumentApprovalStatus.PendingApproval;
    }

    public async Task<ApprovalRecord> DecideAsync(ApprovalDecisionRequest request, long userId, CancellationToken ct = default)
    {
        var record = await _db.ApprovalRecords.FirstOrDefaultAsync(r => r.Id == request.ApprovalRecordId, ct)
            ?? throw new InvalidOperationException("Approval record not found.");

        if (record.Status != DocumentApprovalStatus.PendingApproval)
            throw new InvalidOperationException("Approval record has already been decided.");

        record.Status = request.Approve ? DocumentApprovalStatus.Approved : DocumentApprovalStatus.Rejected;
        record.ActionByUserId = userId;
        record.ActionAtUtc = _clock.UtcNow;
        record.Remarks = request.Remarks;

        await _db.SaveChangesAsync(ct);
        return record;
    }
}
