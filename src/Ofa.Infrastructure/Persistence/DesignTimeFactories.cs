using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Ofa.Common.Time;

namespace Ofa.Infrastructure.Persistence;

/// <summary>
/// Design-time EF Core factory for generating MasterDbContext migrations without requiring a live DB server.
/// Usage: dotnet ef migrations add InitialCreate --context MasterDbContext --output-dir Migrations/Master
/// </summary>
public sealed class MasterDbContextFactory : IDesignTimeDbContextFactory<MasterDbContext>
{
    public MasterDbContext CreateDbContext(string[] args)
    {
        var opt = new DbContextOptionsBuilder<MasterDbContext>()
            .UseMySql(
                "Server=localhost;Port=3306;Database=ofa_master;Uid=root;Pwd=;",
                new MySqlServerVersion(new Version(8, 0, 36)),
                b => b.MigrationsAssembly(typeof(MasterDbContext).Assembly.FullName))
            .Options;

        return new MasterDbContext(opt, new SystemUtcClock());
    }
}

/// <summary>
/// Design-time EF Core factory for generating TenantDbContext migrations without requiring a live DB server.
/// Usage: dotnet ef migrations add InitialCreate --context TenantDbContext --output-dir Migrations/Tenant
/// </summary>
public sealed class TenantDbContextFactory : IDesignTimeDbContextFactory<TenantDbContext>
{
    public TenantDbContext CreateDbContext(string[] args)
    {
        var opt = new DbContextOptionsBuilder<TenantDbContext>()
            .UseMySql(
                "Server=localhost;Port=3306;Database=ofa_tenant_template;Uid=root;Pwd=;",
                new MySqlServerVersion(new Version(8, 0, 36)),
                b => b.MigrationsAssembly(typeof(TenantDbContext).Assembly.FullName))
            .Options;

        return new TenantDbContext(opt, new SystemUtcClock());
    }
}

/// <summary>
/// Safe zero-data-loss migration helper for Master and Tenant databases:
/// - InMemory Dev: uses EnsureCreatedAsync
/// - MySQL Production: creates empty DB if needed, baselines legacy EnsureCreated DBs safely, and applies pending migrations.
/// </summary>
public static class DatabaseSchemaMigrator
{
    public static async Task EnsureOrMigrateMasterAsync(MasterDbContext masterDb, CancellationToken ct = default)
    {
        if (!masterDb.Database.IsRelational())
        {
            await masterDb.Database.EnsureCreatedAsync(ct);
            return;
        }

        var allMigrations = masterDb.Database.GetMigrations().ToList();
        if (allMigrations.Count > 0)
        {
            await BaselinePreExistingDbIfNeededAsync(masterDb, "appmodules", allMigrations[0], ct);
            await masterDb.Database.MigrateAsync(ct);
        }
        else
        {
            await masterDb.Database.EnsureCreatedAsync(ct);
        }
    }

    public static async Task EnsureOrMigrateTenantAsync(TenantDbContext tenantDb, CancellationToken ct = default)
    {
        if (!tenantDb.Database.IsRelational())
        {
            await tenantDb.Database.EnsureCreatedAsync(ct);
            return;
        }

        var allMigrations = tenantDb.Database.GetMigrations().ToList();
        if (allMigrations.Count > 0)
        {
            await BaselinePreExistingDbIfNeededAsync(tenantDb, "companies", allMigrations[0], ct);
            await tenantDb.Database.MigrateAsync(ct);
        }
        else
        {
            await tenantDb.Database.EnsureCreatedAsync(ct);
        }
    }

    private static async Task BaselinePreExistingDbIfNeededAsync(
        DbContext db,
        string markerTableLower,
        string initialMigrationId,
        CancellationToken ct)
    {
        // If tables already exist (from manual .sql import or EnsureCreated) WITHOUT __EFMigrationsHistory,
        // insert the InitialCreate history row so MigrateAsync skips recreating tables and only applies newer migrations.
        try
        {
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TABLE IF NOT EXISTS `__EFMigrationsHistory` (`MigrationId` varchar(150) NOT NULL, `ProductVersion` varchar(32) NOT NULL, PRIMARY KEY (`MigrationId`));",
                ct);

            var applied = await db.Database.GetAppliedMigrationsAsync(ct);
            if (applied.Any()) return;

            var conn = db.Database.GetDbConnection();
            var shouldClose = conn.State != System.Data.ConnectionState.Open;
            if (shouldClose) await conn.OpenAsync(ct);
            long tableCount = 0;
            try
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = $"SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = DATABASE() AND LOWER(TABLE_NAME) = '{markerTableLower}'";
                tableCount = Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
            }
            finally
            {
                if (shouldClose) await conn.CloseAsync();
            }

            if (tableCount > 0)
            {
#pragma warning disable EF1002
                await db.Database.ExecuteSqlRawAsync(
                    $"INSERT IGNORE INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`) VALUES ('{initialMigrationId.Replace("'", "''")}', '8.0.6');",
                    ct);
#pragma warning restore EF1002
            }
        }
        catch
        {
            // Fresh empty schema without marker table — MigrateAsync creates everything from scratch.
        }
    }
}
