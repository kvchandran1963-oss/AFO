using Microsoft.EntityFrameworkCore;
using Ofa.Common.Time;
using Ofa.Domain.Common;
using Ofa.Domain.Entities.Master;

namespace Ofa.Infrastructure.Persistence;

public sealed class MasterDbContext : DbContext
{
    private readonly IClock _clock;

    public MasterDbContext(DbContextOptions<MasterDbContext> options, IClock clock) : base(options)
    {
        _clock = clock;
    }

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<TenantDataStore> TenantDataStores => Set<TenantDataStore>();
    public DbSet<AppModule> AppModules => Set<AppModule>();
    public DbSet<AppMenu> AppMenus => Set<AppMenu>();
    public DbSet<AppMenuAction> AppMenuActions => Set<AppMenuAction>();
    public DbSet<Package> Packages => Set<Package>();
    public DbSet<PackageModule> PackageModules => Set<PackageModule>();
    public DbSet<PackageFeature> PackageFeatures => Set<PackageFeature>();
    public DbSet<PackageLimit> PackageLimits => Set<PackageLimit>();
    public DbSet<TenantSubscription> TenantSubscriptions => Set<TenantSubscription>();
    public DbSet<TenantEntitlementOverride> TenantEntitlementOverrides => Set<TenantEntitlementOverride>();
    public DbSet<TenantSettingPolicy> TenantSettingPolicies => Set<TenantSettingPolicy>();
    public DbSet<ProvisioningJob> ProvisioningJobs => Set<ProvisioningJob>();
    public DbSet<SoftwareVersion> SoftwareVersions => Set<SoftwareVersion>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Tenant>(b =>
        {
            b.HasIndex(x => x.TenantKey).IsUnique();
            b.HasIndex(x => x.Status);
            b.Property(x => x.TenantKey).HasMaxLength(64);
            b.Property(x => x.CompanyName).HasMaxLength(200);
            b.Property(x => x.CountryCode).HasMaxLength(8);
            b.Property(x => x.CurrencyCode).HasMaxLength(8);
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<TenantDataStore>(b =>
        {
            b.HasIndex(x => x.TenantId).IsUnique();
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<AppModule>(b =>
        {
            b.HasIndex(x => x.Key).IsUnique();
            b.Property(x => x.Key).HasMaxLength(64);
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<AppMenu>(b =>
        {
            b.HasIndex(x => x.Key).IsUnique();
            b.HasIndex(x => new { x.AppModuleId, x.SortOrder });
            b.Property(x => x.Key).HasMaxLength(128);
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<AppMenuAction>(b =>
        {
            b.HasIndex(x => new { x.AppMenuId, x.ActionKey });
            b.Property(x => x.ActionKey).HasMaxLength(64);
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<Package>(b =>
        {
            b.HasIndex(x => x.Code).IsUnique();
            b.HasIndex(x => new { x.IsActive, x.Kind });
            b.Property(x => x.Code).HasMaxLength(64);
            b.Property(x => x.MonthlyPrice).HasPrecision(18, 2);
            b.Property(x => x.YearlyPrice).HasPrecision(18, 2);
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<PackageModule>(b =>
        {
            b.HasIndex(x => new { x.PackageId, x.AppModuleId });
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<PackageFeature>(b =>
        {
            b.HasIndex(x => new { x.PackageId, x.FeatureKey });
            b.Property(x => x.FeatureKey).HasMaxLength(128);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<PackageLimit>(b =>
        {
            b.HasIndex(x => new { x.PackageId, x.LimitKey });
            b.Property(x => x.LimitKey).HasMaxLength(64);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<TenantSubscription>(b =>
        {
            b.HasIndex(x => new { x.TenantId, x.IsActive, x.EndsAtUtc });
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<TenantEntitlementOverride>(b =>
        {
            b.HasIndex(x => new { x.TenantId, x.OverrideType, x.Key });
            b.Property(x => x.OverrideType).HasMaxLength(32);
            b.Property(x => x.Key).HasMaxLength(128);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<TenantSettingPolicy>(b =>
        {
            b.HasIndex(x => new { x.TenantId, x.SettingKey }).IsUnique();
            b.Property(x => x.SettingKey).HasMaxLength(160);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<ProvisioningJob>(b =>
        {
            b.HasIndex(x => new { x.TenantId, x.State });
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<SoftwareVersion>(b =>
        {
            b.HasIndex(x => x.IsCurrent);
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        // Use ascii_bin on Guid columns so EF migrations succeed on both MySQL 8 and TiDB Cloud
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var prop in entityType.GetProperties())
            {
                if (prop.ClrType == typeof(Guid) || prop.ClrType == typeof(Guid?))
                    prop.SetCollation("ascii_bin");
            }
        }
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.PublicId == Guid.Empty) entry.Entity.PublicId = Guid.NewGuid();
                entry.Entity.CreatedAtUtc = now;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAtUtc = now;
            }
        }
        return base.SaveChangesAsync(cancellationToken);
    }
}
