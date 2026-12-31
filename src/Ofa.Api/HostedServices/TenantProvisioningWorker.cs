using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Ofa.Common.Security;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Master;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;
using Ofa.Infrastructure.Services;
using Ofa.Infrastructure.Tenancy;

namespace Ofa.Api.HostedServices;

/// <summary>
/// Durable channel-driven BackgroundService that provisions isolated tenant DB schemas
/// (using EF Core Migrations on MySQL or InMemory DB in dev) and seeds ALL primary starter ERP masters.
/// </summary>
public sealed class TenantProvisioningWorker : BackgroundService
{
    private readonly TenantProvisioningQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TenantProvisioningWorker> _logger;

    public TenantProvisioningWorker(
        TenantProvisioningQueue queue,
        IServiceScopeFactory scopeFactory,
        ILogger<TenantProvisioningWorker> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var item in _queue.ReadAllAsync(stoppingToken))
        {
            await ProcessAsync(item, stoppingToken);
        }
    }

    private async Task ProcessAsync(ProvisioningWorkItem item, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var masterDb = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<TenancyOptions>>().Value;

        var tenant = await masterDb.Tenants.Include(t => t.DataStore).FirstOrDefaultAsync(t => t.Id == item.TenantId, ct);
        var job = await masterDb.ProvisioningJobs.OrderByDescending(j => j.Id).FirstOrDefaultAsync(j => j.TenantId == item.TenantId, ct);
        if (tenant is null || tenant.DataStore is null || job is null) return;

        try
        {
            job.State = ProvisioningState.Running;
            job.StartedAtUtc = clock.UtcNow;
            job.CurrentStep = "Creating isolated tenant database & applying schema migrations";
            await masterDb.SaveChangesAsync(ct);

            var dbOptionsBuilder = new DbContextOptionsBuilder<TenantDbContext>();
            if (options.UseInMemoryForDevelopment)
            {
                dbOptionsBuilder.UseInMemoryDatabase(tenant.DataStore.DatabaseName);
            }
            else
            {
                var user = AesEncryptionHelper.Decrypt(tenant.DataStore.EncryptedUsername, options.MasterKey);
                var pass = AesEncryptionHelper.Decrypt(tenant.DataStore.EncryptedPassword, options.MasterKey);
                var dbName = tenant.DataStore.DatabaseName.Replace("`", "");

                // Create empty MySQL schema BEFORE AutoDetect/Migrate so fresh tenant creation succeeds automatically
                var serverConn = $"Server={tenant.DataStore.Server};Port={tenant.DataStore.Port};Uid={user};Pwd={pass};AllowPublicKeyRetrieval=True;SslMode=Preferred;";
                await EnsureMySqlDatabaseExistsAsync(serverConn, dbName, ct);

                var tenantConn = $"Server={tenant.DataStore.Server};Port={tenant.DataStore.Port};Database={dbName};Uid={user};Pwd={pass};AllowPublicKeyRetrieval=True;SslMode=Preferred;";
                dbOptionsBuilder.UseMySql(tenantConn, ServerVersion.AutoDetect(tenantConn));
            }

            await using (var tenantDb = new TenantDbContext(dbOptionsBuilder.Options, clock))
            {
                await DatabaseSchemaMigrator.EnsureOrMigrateTenantAsync(tenantDb, ct);

                job.CurrentStep = "Seeding primary masters (Organization, Chart of Accounts, Taxes, Bill Types, Units, Attributes & Admin)";
                await masterDb.SaveChangesAsync(ct);

                await SeedTenantDefaultsAsync(tenantDb, masterDb, tenant, item, clock, ct);
            }

            tenant.Status = TenantStatus.Active;
            job.State = ProvisioningState.Completed;
            job.CurrentStep = "Completed";
            job.CompletedAtUtc = clock.UtcNow;
            await masterDb.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Provisioning failed for tenant {TenantId}", item.TenantId);
            tenant.Status = TenantStatus.ProvisioningFailed;
            job.State = ProvisioningState.Failed;
            job.ErrorMessage = ex.Message;
            job.CompletedAtUtc = clock.UtcNow;
            await masterDb.SaveChangesAsync(ct);
        }
    }

    private static async Task EnsureMySqlDatabaseExistsAsync(string serverConn, string databaseName, CancellationToken ct)
    {
        var srvOpt = new DbContextOptionsBuilder<TenantDbContext>()
            .UseMySql(serverConn, ServerVersion.AutoDetect(serverConn))
            .Options;

        await using var srvDb = new TenantDbContext(srvOpt, new SystemUtcClock());
        var conn = srvDb.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
            await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"CREATE DATABASE IF NOT EXISTS `{databaseName}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;";
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public static async Task SeedTenantDefaultsAsync(
        TenantDbContext db,
        MasterDbContext masterDb,
        Tenant tenant,
        ProvisioningWorkItem item,
        IClock clock,
        CancellationToken ct)
    {
        if (await db.Companies.AnyAsync(ct)) return;

        // 1. Company, Head Office Branch & Default Godown
        var company = new Company
        {
            Code = tenant.TenantKey.ToUpperInvariant(),
            Name = tenant.CompanyName,
            LegalName = tenant.CompanyName,
            CurrencyCode = tenant.CurrencyCode,
            CurrencySymbol = tenant.CurrencyCode == "INR" ? "₹" : tenant.CurrencyCode,
            StateCode = "32"
        };
        db.Companies.Add(company);
        await db.SaveChangesAsync(ct);

        var branch = new Branch
        {
            CompanyId = company.Id,
            Code = "BR-01",
            Name = "Head Office",
            IsHeadOffice = true,
            StateCode = company.StateCode,
            IsActive = true
        };
        db.Branches.Add(branch);
        await db.SaveChangesAsync(ct);

        var godown = new Godown
        {
            BranchId = branch.Id,
            Code = "GD-01",
            Name = "Main Store",
            IsDefault = true,
            IsActive = true
        };
        db.Godowns.Add(godown);

        var yearStart = new DateOnly(clock.UtcNow.Year, 4, 1);
        if (clock.UtcNow.Month < 4) yearStart = yearStart.AddYears(-1);
        db.FinancialYears.Add(new FinancialYear
        {
            Code = $"{yearStart.Year}-{(yearStart.Year + 1) % 100:D2}",
            StartDate = yearStart,
            EndDate = yearStart.AddYears(1).AddDays(-1),
            IsCurrent = true,
            InvoicePrefixCode = $"{yearStart.Year % 100:D2}-{(yearStart.Year + 1) % 100:D2}"
        });

        // 2. Standard Roles & Company Admin User
        var adminRole = new Role { Code = "ADMIN", Name = "Company Administrator", IsSystemRole = true };
        db.Roles.AddRange(
            adminRole,
            new Role { Code = "MANAGER", Name = "Branch Manager", IsSystemRole = true },
            new Role { Code = "ACCOUNTANT", Name = "Accountant", IsSystemRole = true },
            new Role { Code = "CASHIER", Name = "Billing Cashier", IsSystemRole = true },
            new Role { Code = "STOREKEEPER", Name = "Store / Warehouse Keeper", IsSystemRole = true });
        await db.SaveChangesAsync(ct);

        var (hash, salt) = PasswordHasher.Hash(item.AdminPassword);
        var adminUser = new User
        {
            Username = item.AdminUsername,
            FullName = item.AdminFullName,
            Email = item.AdminEmail,
            PasswordHash = hash,
            PasswordSalt = salt,
            RoleId = adminRole.Id,
            DefaultBranchId = branch.Id,
            DefaultGodownId = godown.Id,
            AllBranchAccess = true,
            IsActive = true
        };
        db.Users.Add(adminUser);

        // 3. Complete Bill Types / Document Numbering Series for all Transaction Kinds
        db.DocumentTypes.AddRange(
            new DocumentType { Code = "SALES-INV", Name = "Tax Invoice", TransactionKind = DocumentTransactionKind.Sales, BranchId = branch.Id, Prefix = "INV", Separator = "/", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "POS-BILL", Name = "Retail POS Bill", TransactionKind = DocumentTransactionKind.PosSale, BranchId = branch.Id, Prefix = "POS", Separator = "/", PaddingLength = 5, IsPos = true, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "SALES-RET", Name = "Sales Return", TransactionKind = DocumentTransactionKind.SalesReturn, BranchId = branch.Id, Prefix = "SRT", Separator = "/", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "SALES-QTN", Name = "Sales Quotation", TransactionKind = DocumentTransactionKind.SalesQuotation, BranchId = branch.Id, Prefix = "QTN", Separator = "/", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "SALES-ORD", Name = "Sales Order", TransactionKind = DocumentTransactionKind.SalesOrder, BranchId = branch.Id, Prefix = "ORD", Separator = "/", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "DEL-NOTE", Name = "Delivery Note", TransactionKind = DocumentTransactionKind.DeliveryNote, BranchId = branch.Id, Prefix = "DLN", Separator = "/", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "PUR-BILL", Name = "Purchase Bill", TransactionKind = DocumentTransactionKind.Purchase, BranchId = branch.Id, Prefix = "PUR", Separator = "/", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "PUR-RET", Name = "Purchase Return", TransactionKind = DocumentTransactionKind.PurchaseReturn, BranchId = branch.Id, Prefix = "PRT", Separator = "/", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "PUR-ORD", Name = "Purchase Order", TransactionKind = DocumentTransactionKind.PurchaseOrder, BranchId = branch.Id, Prefix = "PO", Separator = "/", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "PAY-VCH", Name = "Payment Voucher", TransactionKind = DocumentTransactionKind.PaymentVoucher, BranchId = branch.Id, Prefix = "PAY", Separator = "-", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "REC-VCH", Name = "Receipt Voucher", TransactionKind = DocumentTransactionKind.ReceiptVoucher, BranchId = branch.Id, Prefix = "REC", Separator = "-", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "JOU-VCH", Name = "Journal Voucher", TransactionKind = DocumentTransactionKind.JournalVoucher, BranchId = branch.Id, Prefix = "JRN", Separator = "-", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "CON-VCH", Name = "Contra Voucher", TransactionKind = DocumentTransactionKind.ContraVoucher, BranchId = branch.Id, Prefix = "CON", Separator = "-", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "CRE-NOTE", Name = "Credit Note", TransactionKind = DocumentTransactionKind.CreditNote, BranchId = branch.Id, Prefix = "CN", Separator = "-", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "DEB-NOTE", Name = "Debit Note", TransactionKind = DocumentTransactionKind.DebitNote, BranchId = branch.Id, Prefix = "DN", Separator = "-", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "STK-TRF", Name = "Stock Transfer", TransactionKind = DocumentTransactionKind.StockTransfer, BranchId = branch.Id, Prefix = "TRF", Separator = "/", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "STK-ADJ", Name = "Stock Journal / Physical", TransactionKind = DocumentTransactionKind.StockJournal, BranchId = branch.Id, Prefix = "ADJ", Separator = "/", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true },
            new DocumentType { Code = "PROD-ENT", Name = "Production Entry", TransactionKind = DocumentTransactionKind.ProductionEntry, BranchId = branch.Id, Prefix = "PRD", Separator = "/", PaddingLength = 5, IsDefaultForBranch = true, IsActive = true }
        );

        // 4. GST Tax Slabs & Cess Masters
        db.TaxMasters.AddRange(
            new TaxMaster { Code = "GST-0", Name = "GST 0% (Exempt/Nil)", TotalRatePercent = 0m, CgstPercent = 0m, SgstPercent = 0m, IgstPercent = 0m },
            new TaxMaster { Code = "GST-5", Name = "GST 5%", TotalRatePercent = 5m, CgstPercent = 2.5m, SgstPercent = 2.5m, IgstPercent = 5m },
            new TaxMaster { Code = "GST-12", Name = "GST 12%", TotalRatePercent = 12m, CgstPercent = 6m, SgstPercent = 6m, IgstPercent = 12m },
            new TaxMaster { Code = "GST-18", Name = "GST 18%", TotalRatePercent = 18m, CgstPercent = 9m, SgstPercent = 9m, IgstPercent = 18m },
            new TaxMaster { Code = "GST-28", Name = "GST 28%", TotalRatePercent = 28m, CgstPercent = 14m, SgstPercent = 14m, IgstPercent = 28m }
        );
        db.CessMasters.AddRange(
            new CessMaster { Code = "NONE", Name = "No Cess (0%)", CalculationType = CessCalculationType.Percentage, RatePercent = 0m },
            new CessMaster { Code = "CESS-1", Name = "General Cess 1%", CalculationType = CessCalculationType.Percentage, RatePercent = 1m }
        );

        // 5. Barcode Templates (1-Side & 2-Side), Atomic Sequence & Print Formats
        db.BarcodeTemplates.AddRange(Ofa.Infrastructure.Services.PrintTemplateSeeder.BuildDefaultBarcodeTemplates());
        db.PrintTemplates.AddRange(Ofa.Infrastructure.Services.PrintTemplateSeeder.BuildDefaultPrintTemplates());
        db.BarcodeSequences.Add(new BarcodeSequence
        {
            BranchId = branch.Id,
            Prefix = "OFA",
            Symbology = "CODE128",
            LastIssuedNumber = 0,
            ZeroPadding = 6
        });

        // 6. Default Hierarchical 5-Nature Chart of Accounts + Starter Walk-in Customer & Cash Supplier
        await DefaultChartOfAccountsSeeder.SeedAsync(db, ct);

        var debtorsGrp = await db.LedgerGroups.FirstAsync(g => g.Code == "DEBTORS", ct);
        var creditorsGrp = await db.LedgerGroups.FirstAsync(g => g.Code == "CREDITORS", ct);
        var walkInCustLedger = new Ledger { LedgerGroupId = debtorsGrp.Id, Code = "CUS-WALKIN", Name = "Walk-In Cash Customer", EnableBillByBillAgeing = false };
        var cashSupLedger = new Ledger { LedgerGroupId = creditorsGrp.Id, Code = "SUP-CASH", Name = "General Cash Supplier", EnableBillByBillAgeing = false };
        db.Ledgers.AddRange(walkInCustLedger, cashSupLedger);
        await db.SaveChangesAsync(ct);

        db.Customers.Add(new Customer
        {
            LedgerId = walkInCustLedger.Id,
            BranchId = branch.Id,
            Code = "WALKIN",
            Name = "Walk-In Customer",
            StateCode = branch.StateCode,
            IsActive = true
        });
        db.Suppliers.Add(new Supplier
        {
            LedgerId = cashSupLedger.Id,
            BranchId = branch.Id,
            Code = "CASH-SUP",
            Name = "Cash Purchase Supplier",
            StateCode = branch.StateCode,
            IsActive = true
        });

        // 7. Inventory Primary Masters (Units, Categories, Item Types, Brands, Production Basics)
        db.UnitsOfMeasure.AddRange(
            new UnitOfMeasure { Code = "NOS", Name = "Numbers", UqcCode = "NOS", DecimalPlaces = 0 },
            new UnitOfMeasure { Code = "PCS", Name = "Pieces", UqcCode = "PCS", DecimalPlaces = 0 },
            new UnitOfMeasure { Code = "KGS", Name = "Kilograms", UqcCode = "KGS", DecimalPlaces = 3 },
            new UnitOfMeasure { Code = "BOX", Name = "Box", UqcCode = "BOX", DecimalPlaces = 0 },
            new UnitOfMeasure { Code = "LTR", Name = "Litres", UqcCode = "LTR", DecimalPlaces = 3 },
            new UnitOfMeasure { Code = "MTR", Name = "Metres", UqcCode = "MTR", DecimalPlaces = 2 }
        );
        db.ItemCategories.Add(new ItemCategory { Code = "GEN", Name = "General" });
        db.ItemTypes.AddRange(
            new ItemType { Code = "TRADING", Name = "Trading Goods", TrackInventory = true },
            new ItemType { Code = "RAW", Name = "Raw Material", TrackInventory = true },
            new ItemType { Code = "FINISHED", Name = "Finished Goods", TrackInventory = true },
            new ItemType { Code = "SERVICE", Name = "Service / Non-Stock", TrackInventory = false }
        );
        db.Brands.Add(new Brand { Code = "GENERAL", Name = "Generic / Unbranded" });
        db.ItemDiscountGroups.AddRange(
            new ItemDiscountGroup { Code = "ZERO", Name = "Zero Discount (0%)", DiscountPercent = 0m },
            new ItemDiscountGroup { Code = "STD5", Name = "Standard 5%", DiscountPercent = 5m },
            new ItemDiscountGroup { Code = "VIP10", Name = "VIP 10%", DiscountPercent = 10m }
        );
        db.ItemMaterialTypes.AddRange(
            new ItemMaterialType { Code = "FG", Name = "Finished Goods", IsFinishedGood = true, IsRawMaterial = false },
            new ItemMaterialType { Code = "RM", Name = "Raw Material", IsFinishedGood = false, IsRawMaterial = true }
        );
        db.AnalyticsCentres.Add(new AnalyticsCentre { Code = "GEN", Name = "General Analytics" });
        db.States.AddRange(
            new StateMaster { Code = "32", Name = "KERALA" },
            new StateMaster { Code = "29", Name = "KARNATAKA" },
            new StateMaster { Code = "33", Name = "TAMIL NADU" },
            new StateMaster { Code = "27", Name = "MAHARASHTRA" },
            new StateMaster { Code = "07", Name = "DELHI" },
            new StateMaster { Code = "36", Name = "TELANGANA" },
            new StateMaster { Code = "24", Name = "GUJARAT" }
        );
        db.Currencies.AddRange(
            new CurrencyMaster { Code = "INR", Name = "Indian Rupee", Symbol = "₹", ExchangeRate = 1m, MajorUnit = "Rupees", MinorUnit = "Paise", IsBaseCurrency = true },
            new CurrencyMaster { Code = "USD", Name = "US Dollar", Symbol = "$", ExchangeRate = 85.00m, MajorUnit = "Dollars", MinorUnit = "Cents" },
            new CurrencyMaster { Code = "AED", Name = "UAE Dirham", Symbol = "AED", ExchangeRate = 23.15m, MajorUnit = "Dirhams", MinorUnit = "Fils" },
            new CurrencyMaster { Code = "QAR", Name = "Qatari Riyal", Symbol = "QAR", ExchangeRate = 23.35m, MajorUnit = "Riyals", MinorUnit = "Dirhams" }
        );
        db.Areas.Add(new AreaMaster { Code = "MAIN-AREA", Name = "City Central" });
        db.CustomerTypes.AddRange(
            new CustomerTypeMaster { Code = "RETAIL", Name = "Retail Customer", DefaultDiscountPercent = 0m },
            new CustomerTypeMaster { Code = "WHOLESALE", Name = "Wholesale Dealer", DefaultDiscountPercent = 5m }
        );
        db.LoyaltyPointSettings.Add(new LoyaltyPointSetting { MinPointsToRedeem = 100m, OneCurrencyEquivalentPoints = 100m, OnePointEquivalentCurrency = 1m });
        db.ProductionProcessTypes.Add(new ProductionProcessType { Code = "STD", Name = "Standard Assembly", SequenceOrder = 1 });
        db.ProductionGrades.Add(new ProductionGrade { Code = "GRADE-A", Name = "Standard Grade A" });
        db.ProductionStages.AddRange(
            new ProductionStage { Code = "STG-1", Name = "Raw Material Prep", SequenceOrder = 1 },
            new ProductionStage { Code = "STG-2", Name = "Assembly / Processing", SequenceOrder = 2 },
            new ProductionStage { Code = "STG-3", Name = "Quality Check & Packing", SequenceOrder = 3 }
        );
        db.ProductionStatuses.AddRange(
            new ProductionStatusMaster { Code = "QUEUED", Name = "Queued", CompletionPercent = 0m },
            new ProductionStatusMaster { Code = "WIP", Name = "Work In Progress", CompletionPercent = 50m },
            new ProductionStatusMaster { Code = "DONE", Name = "Completed", CompletionPercent = 100m }
        );

        // 8. Default Off Approval Rules (ready to toggle ON per transaction in Governance UI)
        foreach (DocumentTransactionKind kind in Enum.GetValues<DocumentTransactionKind>())
        {
            db.ApprovalRules.Add(new ApprovalRule
            {
                TransactionKind = kind,
                BranchId = branch.Id,
                IsApprovalRequired = false,
                RequiredLevels = 1,
                AutoApproveBelowAmount = 0m,
                IsActive = true
            });
        }

        // 9. Seed SuperAdmin-assigned initial company settings from Master DB policy
        var initialPolicies = await masterDb.TenantSettingPolicies
            .AsNoTracking()
            .Where(p => p.TenantId == tenant.Id && p.InitialValueJson != null)
            .ToListAsync(ct);

        foreach (var policy in initialPolicies)
        {
            db.SettingEntries.Add(new SettingEntry
            {
                Key = policy.SettingKey,
                Scope = SettingScope.Company,
                ValueJson = policy.InitialValueJson!,
                RowVersion = 1,
                CreatedByUserId = adminUser.Id
            });
        }

        await db.SaveChangesAsync(ct);
    }
}
