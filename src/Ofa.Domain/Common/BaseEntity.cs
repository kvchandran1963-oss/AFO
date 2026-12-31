namespace Ofa.Domain.Common;

/// <summary>
/// Base entity shared across Master and Tenant databases with soft-delete and UTC audit metadata.
/// </summary>
public abstract class BaseEntity
{
    public long Id { get; set; }
    public Guid PublicId { get; set; } = Guid.NewGuid();
    public bool IsDeleted { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
    public long? CreatedByUserId { get; set; }
    public long? UpdatedByUserId { get; set; }
}

/// <summary>
/// Entity scoped to a branch, tracking replication lineage to prevent infinite sync loops.
/// </summary>
public abstract class BranchScopedEntity : BaseEntity
{
    public long BranchId { get; set; }

    /// <summary>
    /// Original branch from which this record was replicated, if created via BranchSyncEngine.
    /// </summary>
    public long? OriginBranchId { get; set; }

    /// <summary>
    /// Original record ID in the source branch, used for idempotent updates and loop prevention.
    /// </summary>
    public long? OriginRecordId { get; set; }

    /// <summary>
    /// Sync rule that triggered replication, if applicable.
    /// </summary>
    public long? AppliedSyncRuleId { get; set; }
}
