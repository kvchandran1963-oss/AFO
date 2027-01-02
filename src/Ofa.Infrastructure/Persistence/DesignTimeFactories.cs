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

        await EnsureLatestColumnsAndTablesAsync(tenantDb, ct);
    }

    private static async Task EnsureLatestColumnsAndTablesAsync(TenantDbContext db, CancellationToken ct)
    {
        await EnsureColumnAsync(db, "ItemTypes", "ProfileKind", "varchar(40) NOT NULL DEFAULT 'Standard'", ct);
        await EnsureColumnAsync(db, "Items", "ProfileAttributesJson", "longtext NULL", ct);
        await EnsureColumnAsync(db, "SalesInvoiceLines", "SerialOrChassisNo", "varchar(120) NULL", ct);
        await EnsureColumnAsync(db, "SalesInvoiceLines", "ExtraDetails", "varchar(250) NULL", ct);
        await EnsureColumnAsync(db, "PurchaseInvoiceLines", "SerialOrChassisNo", "varchar(120) NULL", ct);
        await EnsureColumnAsync(db, "PurchaseInvoiceLines", "ExtraDetails", "varchar(250) NULL", ct);
        await EnsureColumnAsync(db, "ClinicDoctors", "RegistrationFee", "decimal(18,2) NOT NULL DEFAULT 50.00", ct);
        await EnsureColumnAsync(db, "ClinicDoctors", "WorkingDays", "varchar(80) NOT NULL DEFAULT 'Mon,Tue,Wed,Thu,Fri,Sat'", ct);
        await EnsureColumnAsync(db, "ClinicDoctors", "StartTime", "varchar(10) NOT NULL DEFAULT '09:00'", ct);
        await EnsureColumnAsync(db, "ClinicDoctors", "EndTime", "varchar(10) NOT NULL DEFAULT '17:00'", ct);
        await EnsureColumnAsync(db, "ClinicDoctors", "SlotMinutes", "int NOT NULL DEFAULT 15", ct);
        await EnsureColumnAsync(db, "ClinicConsultations", "ExaminationFindings", "varchar(500) NULL", ct);
        await EnsureColumnAsync(db, "ClinicConsultations", "Advice", "varchar(500) NULL", ct);
        await EnsureColumnAsync(db, "ClinicConsultations", "ReferralNote", "varchar(300) NULL", ct);
        await EnsureColumnAsync(db, "ClinicConsultations", "RegistrationFee", "decimal(18,2) NOT NULL DEFAULT 0.00", ct);
        await EnsureColumnAsync(db, "ClinicConsultations", "DispensedBy", "varchar(120) NULL", ct);
        await EnsureColumnAsync(db, "ClinicConsultations", "DispensedAtUtc", "datetime(6) NULL", ct);
        await EnsureColumnAsync(db, "ClinicLabOrders", "PerformedBy", "varchar(120) NULL", ct);
        await EnsureColumnAsync(db, "PosTerminalDevices", "ItemScope", "varchar(30) NOT NULL DEFAULT 'All'", ct);
        await EnsureColumnAsync(db, "PosTerminalDevices", "AllocatedCategoryIds", "varchar(500) NULL", ct);
        await EnsureColumnAsync(db, "PosTerminalDevices", "AllocatedBrandIds", "varchar(500) NULL", ct);
        await EnsureColumnAsync(db, "PosTerminalDevices", "AllocatedSupplierIds", "varchar(500) NULL", ct);
        await EnsureColumnAsync(db, "PosTerminalDevices", "AllocatedAreaIds", "varchar(500) NULL", ct);
        await EnsureColumnAsync(db, "PosTerminalDevices", "AllocatedRouteIds", "varchar(500) NULL", ct);
        await EnsureColumnAsync(db, "PosTerminalDevices", "DefaultSalesDocTypeId", "bigint NULL", ct);
        await EnsureColumnAsync(db, "PosTerminalDevices", "DefaultOrderDocTypeId", "bigint NULL", ct);
        await EnsureColumnAsync(db, "PosTerminalDevices", "DefaultReturnDocTypeId", "bigint NULL", ct);
        await EnsureColumnAsync(db, "PosTerminalDevices", "DefaultReceiptDocTypeId", "bigint NULL", ct);
        await EnsureColumnAsync(db, "PosTerminalDevices", "AssignedUserId", "bigint NULL", ct);
        await EnsureColumnAsync(db, "PosTerminalDevices", "CanViewPurchaseRate", "tinyint(1) NOT NULL DEFAULT 0", ct);
        await EnsureColumnAsync(db, "PosTerminalDevices", "MaxDiscountPercent", "decimal(18,2) NOT NULL DEFAULT 100.00", ct);
        await EnsureColumnAsync(db, "PosTerminalDevices", "Platform", "varchar(30) NULL", ct);
        await EnsureColumnAsync(db, "PosTerminalDevices", "AppVersion", "varchar(30) NULL", ct);
        await EnsureColumnAsync(db, "PosTerminalDevices", "LastSyncAtUtc", "datetime(6) NULL", ct);

        var clinicDdl = new[]
        {
            """
            CREATE TABLE IF NOT EXISTS `ClinicDoctors` (
              `Id` bigint NOT NULL AUTO_INCREMENT,
              `Code` varchar(40) NOT NULL,
              `Name` varchar(150) NOT NULL,
              `Specialization` varchar(120) NOT NULL,
              `ConsultationFee` decimal(18,2) NOT NULL DEFAULT 300.00,
              `Phone` varchar(40) NULL,
              `IsActive` tinyint(1) NOT NULL DEFAULT 1,
              `CreatedAtUtc` datetime(6) NOT NULL,
              `UpdatedAtUtc` datetime(6) NULL,
              `IsDeleted` tinyint(1) NOT NULL DEFAULT 0,
              PRIMARY KEY (`Id`)
            );
            """,
            """
            CREATE TABLE IF NOT EXISTS `ClinicPatients` (
              `Id` bigint NOT NULL AUTO_INCREMENT,
              `PatientCode` varchar(40) NOT NULL,
              `Name` varchar(150) NOT NULL,
              `Phone` varchar(40) NULL,
              `Gender` varchar(20) NOT NULL,
              `DateOfBirth` date NULL,
              `BloodGroup` varchar(16) NULL,
              `Allergies` varchar(250) NULL,
              `ChronicConditions` varchar(250) NULL,
              `EmergencyContact` varchar(120) NULL,
              `LinkedCustomerId` bigint NULL,
              `CreatedAtUtc` datetime(6) NOT NULL,
              `UpdatedAtUtc` datetime(6) NULL,
              `IsDeleted` tinyint(1) NOT NULL DEFAULT 0,
              PRIMARY KEY (`Id`)
            );
            """,
            """
            CREATE TABLE IF NOT EXISTS `ClinicAppointments` (
              `Id` bigint NOT NULL AUTO_INCREMENT,
              `AppointmentNumber` varchar(40) NOT NULL,
              `PatientId` bigint NOT NULL,
              `DoctorId` bigint NOT NULL,
              `AppointmentDate` date NOT NULL,
              `SlotTime` varchar(20) NOT NULL,
              `Status` varchar(30) NOT NULL,
              `Reason` varchar(250) NULL,
              `Notes` varchar(500) NULL,
              `CreatedAtUtc` datetime(6) NOT NULL,
              `UpdatedAtUtc` datetime(6) NULL,
              `IsDeleted` tinyint(1) NOT NULL DEFAULT 0,
              PRIMARY KEY (`Id`)
            );
            """,
            """
            CREATE TABLE IF NOT EXISTS `ClinicConsultations` (
              `Id` bigint NOT NULL AUTO_INCREMENT,
              `AppointmentId` bigint NULL,
              `PatientId` bigint NOT NULL,
              `DoctorId` bigint NOT NULL,
              `VisitDate` date NOT NULL,
              `VitalsJson` longtext NULL,
              `ChiefComplaint` varchar(500) NULL,
              `Diagnosis` varchar(500) NULL,
              `DoctorNotes` longtext NULL,
              `FollowUpDate` date NULL,
              `BilledInvoiceId` bigint NULL,
              `CreatedAtUtc` datetime(6) NOT NULL,
              `UpdatedAtUtc` datetime(6) NULL,
              `IsDeleted` tinyint(1) NOT NULL DEFAULT 0,
              PRIMARY KEY (`Id`)
            );
            """,
            """
            CREATE TABLE IF NOT EXISTS `ClinicPrescriptionItems` (
              `Id` bigint NOT NULL AUTO_INCREMENT,
              `ConsultationId` bigint NOT NULL,
              `ItemId` bigint NULL,
              `MedicineName` varchar(180) NOT NULL,
              `Dosage` varchar(80) NULL,
              `Frequency` varchar(40) NOT NULL,
              `DurationDays` int NOT NULL DEFAULT 5,
              `Quantity` decimal(18,3) NOT NULL DEFAULT 1.000,
              `Instructions` varchar(250) NULL,
              `CreatedAtUtc` datetime(6) NOT NULL,
              `UpdatedAtUtc` datetime(6) NULL,
              `IsDeleted` tinyint(1) NOT NULL DEFAULT 0,
              PRIMARY KEY (`Id`)
            );
            """,
            """
            CREATE TABLE IF NOT EXISTS `ClinicTestsCatalog` (
              `Id` bigint NOT NULL AUTO_INCREMENT,
              `Code` varchar(40) NOT NULL,
              `Name` varchar(150) NOT NULL,
              `Category` varchar(60) NOT NULL,
              `SampleType` varchar(60) NOT NULL,
              `NormalRange` varchar(120) NULL,
              `Unit` varchar(40) NULL,
              `Price` decimal(18,2) NOT NULL DEFAULT 0.00,
              `LinkedItemId` bigint NULL,
              `IsActive` tinyint(1) NOT NULL DEFAULT 1,
              `CreatedAtUtc` datetime(6) NOT NULL,
              `UpdatedAtUtc` datetime(6) NULL,
              `IsDeleted` tinyint(1) NOT NULL DEFAULT 0,
              PRIMARY KEY (`Id`)
            );
            """,
            """
            CREATE TABLE IF NOT EXISTS `ClinicLabOrders` (
              `Id` bigint NOT NULL AUTO_INCREMENT,
              `ConsultationId` bigint NOT NULL,
              `PatientId` bigint NOT NULL,
              `TestCatalogId` bigint NOT NULL,
              `TestName` varchar(150) NOT NULL,
              `Status` varchar(30) NOT NULL,
              `ResultValue` varchar(150) NULL,
              `ResultFlag` varchar(20) NOT NULL,
              `TechnicianRemarks` varchar(300) NULL,
              `TestedAtUtc` datetime(6) NULL,
              `CreatedAtUtc` datetime(6) NOT NULL,
              `UpdatedAtUtc` datetime(6) NULL,
              `IsDeleted` tinyint(1) NOT NULL DEFAULT 0,
              PRIMARY KEY (`Id`)
            );
            """,
            """
            CREATE TABLE IF NOT EXISTS `MobileLocationLogs` (
              `Id` bigint NOT NULL AUTO_INCREMENT,
              `DeviceNumber` varchar(80) NOT NULL,
              `UserId` bigint NOT NULL,
              `Latitude` double NOT NULL,
              `Longitude` double NOT NULL,
              `ActivityType` varchar(30) NOT NULL,
              `CustomerId` bigint NULL,
              `ReferenceNumber` varchar(80) NULL,
              `Notes` varchar(300) NULL,
              `BatteryPercent` int NULL,
              `CapturedAtUtc` datetime(6) NOT NULL,
              `CreatedAtUtc` datetime(6) NOT NULL,
              `UpdatedAtUtc` datetime(6) NULL,
              `IsDeleted` tinyint(1) NOT NULL DEFAULT 0,
              PRIMARY KEY (`Id`)
            );
            """,
            """
            CREATE TABLE IF NOT EXISTS `MobileIdempotencyRecords` (
              `Id` bigint NOT NULL AUTO_INCREMENT,
              `ClientOfflineId` varchar(100) NOT NULL,
              `EntityKind` varchar(30) NOT NULL,
              `CreatedEntityId` bigint NOT NULL,
              `CreatedDocumentNumber` varchar(80) NOT NULL,
              `CreatedAtUtc` datetime(6) NOT NULL,
              `UpdatedAtUtc` datetime(6) NULL,
              `IsDeleted` tinyint(1) NOT NULL DEFAULT 0,
              PRIMARY KEY (`Id`)
            );
            """
        };

        foreach (var sql in clinicDdl)
        {
            await db.Database.ExecuteSqlRawAsync(sql, ct);
        }
    }

    private static async Task EnsureColumnAsync(DbContext db, string tableName, string columnName, string columnDef, CancellationToken ct)
    {
        var conn = db.Database.GetDbConnection();
        var shouldClose = conn.State != System.Data.ConnectionState.Open;
        if (shouldClose) await conn.OpenAsync(ct);
        long exists = 0;
        try
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND LOWER(TABLE_NAME) = '{tableName.ToLowerInvariant()}' AND LOWER(COLUMN_NAME) = '{columnName.ToLowerInvariant()}'";
            exists = Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
        }
        finally
        {
            if (shouldClose) await conn.CloseAsync();
        }

        if (exists == 0)
        {
#pragma warning disable EF1002
            await db.Database.ExecuteSqlRawAsync($"ALTER TABLE `{tableName}` ADD COLUMN `{columnName}` {columnDef};", ct);
#pragma warning restore EF1002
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
