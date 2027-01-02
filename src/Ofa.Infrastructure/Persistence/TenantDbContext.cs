using Microsoft.EntityFrameworkCore;
using Ofa.Common.Time;
using Ofa.Domain.Common;
using Ofa.Domain.Entities.Tenant;

namespace Ofa.Infrastructure.Persistence;

public sealed class TenantDbContext : DbContext
{
    private readonly IClock _clock;

    public TenantDbContext(DbContextOptions<TenantDbContext> options, IClock clock) : base(options)
    {
        _clock = clock;
    }

    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Godown> Godowns => Set<Godown>();
    public DbSet<FinancialYear> FinancialYears => Set<FinancialYear>();
    public DbSet<FyOpeningBalanceSnapshot> FyOpeningBalanceSnapshots => Set<FyOpeningBalanceSnapshot>();
    public DbSet<FyOpeningStockSnapshot> FyOpeningStockSnapshots => Set<FyOpeningStockSnapshot>();
    public DbSet<ChequeRegisterEntry> ChequeRegisterEntries => Set<ChequeRegisterEntry>();
    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();
    public DbSet<StockAdjustmentLine> StockAdjustmentLines => Set<StockAdjustmentLine>();

    // Batch #4: Quotations, Delivery Notes, Loadsheets, Job Cards, Material Issues, Price Lists, Multi-UOM & Kit Bundles
    public DbSet<SalesQuotation> SalesQuotations => Set<SalesQuotation>();
    public DbSet<SalesQuotationLine> SalesQuotationLines => Set<SalesQuotationLine>();
    public DbSet<DeliveryNote> DeliveryNotes => Set<DeliveryNote>();
    public DbSet<DeliveryNoteLine> DeliveryNoteLines => Set<DeliveryNoteLine>();
    public DbSet<Loadsheet> Loadsheets => Set<Loadsheet>();
    public DbSet<LoadsheetInvoiceLink> LoadsheetInvoiceLinks => Set<LoadsheetInvoiceLink>();
    public DbSet<ProductionProcessType> ProductionProcessTypes => Set<ProductionProcessType>();
    public DbSet<ProductionGrade> ProductionGrades => Set<ProductionGrade>();
    public DbSet<ProductionJobCard> ProductionJobCards => Set<ProductionJobCard>();
    public DbSet<MaterialIssue> MaterialIssues => Set<MaterialIssue>();
    public DbSet<MaterialIssueLine> MaterialIssueLines => Set<MaterialIssueLine>();
    public DbSet<PriceList> PriceLists => Set<PriceList>();
    public DbSet<PriceListItem> PriceListItems => Set<PriceListItem>();
    public DbSet<ItemUnitConversion> ItemUnitConversions => Set<ItemUnitConversion>();
    public DbSet<KitBundle> KitBundles => Set<KitBundle>();
    public DbSet<KitBundleItem> KitBundleItems => Set<KitBundleItem>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserBranchAccess> UserBranchAccesses => Set<UserBranchAccess>();
    public DbSet<UserMenuPermission> UserMenuPermissions => Set<UserMenuPermission>();
    public DbSet<SettingEntry> SettingEntries => Set<SettingEntry>();
    public DbSet<DocumentType> DocumentTypes => Set<DocumentType>();
    public DbSet<DocumentSequence> DocumentSequences => Set<DocumentSequence>();
    public DbSet<TaxMaster> TaxMasters => Set<TaxMaster>();
    public DbSet<CessMaster> CessMasters => Set<CessMaster>();
    public DbSet<HsnCode> HsnCodes => Set<HsnCode>();
    public DbSet<BranchSyncRule> BranchSyncRules => Set<BranchSyncRule>();
    public DbSet<BranchSyncRuleFilter> BranchSyncRuleFilters => Set<BranchSyncRuleFilter>();
    public DbSet<BranchSyncRuleOverride> BranchSyncRuleOverrides => Set<BranchSyncRuleOverride>();
    public DbSet<BranchSyncLog> BranchSyncLogs => Set<BranchSyncLog>();
    public DbSet<BarcodeSequence> BarcodeSequences => Set<BarcodeSequence>();
    public DbSet<BarcodeTemplate> BarcodeTemplates => Set<BarcodeTemplate>();
    public DbSet<BarcodePrintBatch> BarcodePrintBatches => Set<BarcodePrintBatch>();
    public DbSet<BarcodePrintItem> BarcodePrintItems => Set<BarcodePrintItem>();
    public DbSet<PrintTemplate> PrintTemplates => Set<PrintTemplate>();
    public DbSet<GstComplianceConfig> GstComplianceConfigs => Set<GstComplianceConfig>();
    public DbSet<EInvoiceRecord> EInvoiceRecords => Set<EInvoiceRecord>();
    public DbSet<EWayBillRecord> EWayBillRecords => Set<EWayBillRecord>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    // ERP Masters & Delta Sync
    public DbSet<StateMaster> States => Set<StateMaster>();
    public DbSet<DistrictMaster> Districts => Set<DistrictMaster>();
    public DbSet<AreaMaster> Areas => Set<AreaMaster>();
    public DbSet<RouteMaster> Routes => Set<RouteMaster>();
    public DbSet<CustomerTypeMaster> CustomerTypes => Set<CustomerTypeMaster>();
    public DbSet<SalesAgent> SalesAgents => Set<SalesAgent>();
    public DbSet<CurrencyMaster> Currencies => Set<CurrencyMaster>();
    public DbSet<BankMaster> Banks => Set<BankMaster>();
    public DbSet<DriverMaster> Drivers => Set<DriverMaster>();
    public DbSet<VehicleMaster> Vehicles => Set<VehicleMaster>();
    public DbSet<CouponMaster> Coupons => Set<CouponMaster>();
    public DbSet<LoyaltyPointSetting> LoyaltyPointSettings => Set<LoyaltyPointSetting>();
    public DbSet<PosTerminalDevice> PosTerminalDevices => Set<PosTerminalDevice>();
    public DbSet<PrinterConfig> PrinterConfigs => Set<PrinterConfig>();
    public DbSet<AnalyticsCentre> AnalyticsCentres => Set<AnalyticsCentre>();
    public DbSet<ItemDiscountGroup> ItemDiscountGroups => Set<ItemDiscountGroup>();
    public DbSet<ItemMaterialType> ItemMaterialTypes => Set<ItemMaterialType>();
    public DbSet<ItemQuantityPriceSlab> ItemQuantityPriceSlabs => Set<ItemQuantityPriceSlab>();
    public DbSet<ItemAlternateMapping> ItemAlternateMappings => Set<ItemAlternateMapping>();
    public DbSet<ItemMedia> ItemMedias => Set<ItemMedia>();
    public DbSet<ItemFeatureValue> ItemFeatureValues => Set<ItemFeatureValue>();
    public DbSet<ProductionStage> ProductionStages => Set<ProductionStage>();
    public DbSet<ProductionStatusMaster> ProductionStatuses => Set<ProductionStatusMaster>();
    public DbSet<ProductionFieldLabel> ProductionFieldLabels => Set<ProductionFieldLabel>();
    public DbSet<LedgerGroup> LedgerGroups => Set<LedgerGroup>();
    public DbSet<Ledger> Ledgers => Set<Ledger>();
    public DbSet<CostCentre> CostCentres => Set<CostCentre>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Transporter> Transporters => Set<Transporter>();
    public DbSet<ItemCategory> ItemCategories => Set<ItemCategory>();
    public DbSet<ItemSubCategory> ItemSubCategories => Set<ItemSubCategory>();
    public DbSet<ItemType> ItemTypes => Set<ItemType>();
    public DbSet<UnitOfMeasure> UnitsOfMeasure => Set<UnitOfMeasure>();
    public DbSet<Brand> Brands => Set<Brand>();
    public DbSet<ItemColour> ItemColours => Set<ItemColour>();
    public DbSet<ItemSize> ItemSizes => Set<ItemSize>();
    public DbSet<ItemDesign> ItemDesigns => Set<ItemDesign>();
    public DbSet<ItemRack> ItemRacks => Set<ItemRack>();
    public DbSet<Item> Items => Set<Item>();
    public DbSet<MasterSyncVersion> MasterSyncVersions => Set<MasterSyncVersion>();

    // Governance & Approvals
    public DbSet<ApprovalRule> ApprovalRules => Set<ApprovalRule>();
    public DbSet<ApprovalRecord> ApprovalRecords => Set<ApprovalRecord>();

    // Core Transactions, Materialized Balances & Bill-by-Bill Ageing
    public DbSet<SalesOrder> SalesOrders => Set<SalesOrder>();
    public DbSet<SalesOrderLine> SalesOrderLines => Set<SalesOrderLine>();
    public DbSet<SalesInvoice> SalesInvoices => Set<SalesInvoice>();
    public DbSet<SalesInvoiceLine> SalesInvoiceLines => Set<SalesInvoiceLine>();
    public DbSet<PurchaseInvoice> PurchaseInvoices => Set<PurchaseInvoice>();
    public DbSet<PurchaseInvoiceLine> PurchaseInvoiceLines => Set<PurchaseInvoiceLine>();
    public DbSet<Voucher> Vouchers => Set<Voucher>();
    public DbSet<VoucherLine> VoucherLines => Set<VoucherLine>();
    public DbSet<ItemLedgerEntry> ItemLedgerEntries => Set<ItemLedgerEntry>();
    public DbSet<ItemStockBalance> ItemStockBalances => Set<ItemStockBalance>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<LedgerBalance> LedgerBalances => Set<LedgerBalance>();
    public DbSet<BillAgeing> BillAgeings => Set<BillAgeing>();
    public DbSet<BillAgeingAllocation> BillAgeingAllocations => Set<BillAgeingAllocation>();

    // Supermarket Multi-Floor Token, Transfers & Production
    public DbSet<ShoppingToken> ShoppingTokens => Set<ShoppingToken>();
    public DbSet<ShoppingTokenLine> ShoppingTokenLines => Set<ShoppingTokenLine>();
    public DbSet<StockTransfer> StockTransfers => Set<StockTransfer>();
    public DbSet<StockTransferLine> StockTransferLines => Set<StockTransferLine>();
    public DbSet<BillOfMaterial> BillsOfMaterial => Set<BillOfMaterial>();
    public DbSet<BomMaterialLine> BomMaterialLines => Set<BomMaterialLine>();
    public DbSet<BomOverheadLine> BomOverheadLines => Set<BomOverheadLine>();
    public DbSet<ProductionEntry> ProductionEntries => Set<ProductionEntry>();

    // Small-Scale Clinic & EMR Module
    public DbSet<ClinicDoctor> ClinicDoctors => Set<ClinicDoctor>();
    public DbSet<ClinicPatient> ClinicPatients => Set<ClinicPatient>();
    public DbSet<ClinicAppointment> ClinicAppointments => Set<ClinicAppointment>();
    public DbSet<ClinicConsultation> ClinicConsultations => Set<ClinicConsultation>();
    public DbSet<ClinicPrescriptionItem> ClinicPrescriptionItems => Set<ClinicPrescriptionItem>();
    public DbSet<ClinicTestCatalog> ClinicTestsCatalog => Set<ClinicTestCatalog>();
    public DbSet<ClinicLabOrder> ClinicLabOrders => Set<ClinicLabOrder>();

    // Mobile Field Sales / Van POS Tracking & Idempotency
    public DbSet<MobileLocationLog> MobileLocationLogs => Set<MobileLocationLog>();
    public DbSet<MobileIdempotencyRecord> MobileIdempotencyRecords => Set<MobileIdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Branch>(b =>
        {
            b.Property(x => x.Code).HasMaxLength(32);
            b.Property(x => x.Name).HasMaxLength(200);
            b.HasIndex(x => x.Code).IsUnique();
            b.HasIndex(x => new { x.IsActive, x.IsHeadOffice });
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<Godown>(b =>
        {
            b.Property(x => x.Code).HasMaxLength(32);
            b.HasIndex(x => new { x.BranchId, x.Code });
            b.HasIndex(x => new { x.BranchId, x.IsDefault, x.IsActive });
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<FinancialYear>(b =>
        {
            b.Property(x => x.Code).HasMaxLength(32);
            b.HasIndex(x => x.Code).IsUnique();
            b.HasIndex(x => new { x.IsCurrent, x.StartDate });
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<User>(b =>
        {
            b.Property(x => x.Username).HasMaxLength(64);
            b.HasIndex(x => x.Username).IsUnique();
            b.HasIndex(x => new { x.IsActive, x.RoleId });
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<UserBranchAccess>(b =>
        {
            b.HasIndex(x => new { x.UserId, x.BranchId });
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<UserMenuPermission>(b =>
        {
            b.Property(x => x.MenuKey).HasMaxLength(128);
            b.Property(x => x.ActionKey).HasMaxLength(64);
            b.HasIndex(x => new { x.UserId, x.MenuKey, x.ActionKey });
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<SettingEntry>(b =>
        {
            b.Property(x => x.Key).HasMaxLength(160);
            b.HasIndex(x => new { x.Key, x.Scope, x.BranchId, x.GodownId, x.UserId, x.TerminalId }).IsUnique();
            b.HasIndex(x => new { x.Scope, x.BranchId });
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<DocumentType>(b =>
        {
            b.Property(x => x.Code).HasMaxLength(64);
            b.HasIndex(x => new { x.Code, x.BranchId }).IsUnique();
            b.HasIndex(x => new { x.BranchId, x.TransactionKind, x.IsActive, x.IsDefaultForBranch });
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<DocumentSequence>(b =>
        {
            b.HasIndex(x => new { x.DocumentTypeId, x.BranchId, x.FinancialYearId }).IsUnique();
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<TaxMaster>(b =>
        {
            b.Property(x => x.Code).HasMaxLength(32);
            b.HasIndex(x => new { x.IsActive, x.TotalRatePercent });
            b.Property(x => x.TotalRatePercent).HasPrecision(9, 4);
            b.Property(x => x.CgstPercent).HasPrecision(9, 4);
            b.Property(x => x.SgstPercent).HasPrecision(9, 4);
            b.Property(x => x.IgstPercent).HasPrecision(9, 4);
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<CessMaster>(b =>
        {
            b.Property(x => x.Code).HasMaxLength(32);
            b.HasIndex(x => x.IsActive);
            b.Property(x => x.RatePercent).HasPrecision(9, 4);
            b.Property(x => x.FixedAmountPerUnit).HasPrecision(18, 4);
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<BranchSyncRule>(b =>
        {
            b.HasIndex(x => new { x.SourceBranchId, x.EntityType, x.IsActive });
            b.Property(x => x.RatePercent).HasPrecision(9, 4);
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<BranchSyncRuleOverride>(b =>
        {
            b.Property(x => x.TargetType).HasMaxLength(32);
            b.HasIndex(x => new { x.BranchSyncRuleId, x.TargetType, x.TargetRecordId });
            b.Property(x => x.CustomRatePercent).HasPrecision(9, 4);
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<BranchSyncLog>(b =>
        {
            b.Property(x => x.Outcome).HasMaxLength(32);
            b.HasIndex(x => new { x.SourceRecordId, x.TargetBranchId, x.Outcome });
            b.HasIndex(x => new { x.BranchSyncRuleId, x.EntityType });
            b.Property(x => x.AppliedRatePercent).HasPrecision(9, 4);
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<BarcodeSequence>(b =>
        {
            b.Property(x => x.Prefix).HasMaxLength(24);
            b.Property(x => x.Symbology).HasMaxLength(24);
            b.HasIndex(x => new { x.BranchId, x.CategoryId });
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<PrintTemplate>(b =>
        {
            b.Property(x => x.Code).HasMaxLength(64);
            b.Property(x => x.Name).HasMaxLength(128);
            b.Property(x => x.DocumentKind).HasMaxLength(32);
            b.Property(x => x.PaperSize).HasMaxLength(24);
            b.Property(x => x.Orientation).HasMaxLength(8);
            b.Property(x => x.LayoutStyle).HasMaxLength(24);
            b.Property(x => x.AccentColor).HasMaxLength(24);
            b.HasIndex(x => x.Code).IsUnique();
            b.HasIndex(x => new { x.DocumentKind, x.IsDefault, x.IsActive });
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<BarcodeTemplate>(b =>
        {
            b.HasIndex(x => x.IsDefault);
            b.Property(x => x.WidthMm).HasPrecision(9, 2);
            b.Property(x => x.HeightMm).HasPrecision(9, 2);
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<BarcodePrintBatch>(b =>
        {
            b.Property(x => x.BatchNumber).HasMaxLength(64);
            b.HasIndex(x => x.BatchNumber);
            b.HasIndex(x => new { x.BranchId, x.SourceType, x.SourceDocumentId });
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<BarcodePrintItem>(b =>
        {
            b.Property(x => x.BarcodeValue).HasMaxLength(128);
            b.Property(x => x.Symbology).HasMaxLength(24);
            b.HasIndex(x => new { x.BarcodePrintBatchId, x.ItemId });
            b.HasIndex(x => x.BarcodeValue);
            b.Property(x => x.Mrp).HasPrecision(18, 4);
            b.Property(x => x.SalesRate).HasPrecision(18, 4);
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<Company>().HasQueryFilter(x => !x.IsDeleted);
        modelBuilder.Entity<Role>().HasQueryFilter(x => !x.IsDeleted);
        modelBuilder.Entity<HsnCode>(b =>
        {
            b.Property(x => x.Code).HasMaxLength(32);
            b.HasIndex(x => x.Code);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<BranchSyncRuleFilter>(b =>
        {
            b.HasIndex(x => x.BranchSyncRuleId);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<GstComplianceConfig>(b =>
        {
            b.Property(x => x.Gstin).HasMaxLength(32);
            b.HasIndex(x => new { x.BranchId, x.IsActive });
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<EInvoiceRecord>(b =>
        {
            b.Property(x => x.Irn).HasMaxLength(128);
            b.Property(x => x.Status).HasMaxLength(32);
            b.HasIndex(x => new { x.BranchId, x.SourceDocumentId, x.Status });
            b.HasIndex(x => x.Irn);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<EWayBillRecord>(b =>
        {
            b.Property(x => x.SourceKind).HasMaxLength(32);
            b.Property(x => x.EwbNumber).HasMaxLength(64);
            b.HasIndex(x => new { x.BranchId, x.SourceKind, x.SourceDocumentId });
            b.HasIndex(x => x.EwbNumber);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<AuditLog>(b =>
        {
            b.Property(x => x.EntityName).HasMaxLength(128);
            b.Property(x => x.EntityId).HasMaxLength(64);
            b.HasIndex(x => new { x.EntityName, x.EntityId });
            b.HasIndex(x => x.CreatedAtUtc);
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        // Masters + Performance Indexes
        modelBuilder.Entity<MasterSyncVersion>(b =>
        {
            b.Property(x => x.EntityName).HasMaxLength(64);
            b.HasIndex(x => x.EntityName).IsUnique();
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<Item>(b =>
        {
            b.Property(x => x.Code).HasMaxLength(64);
            b.Property(x => x.Name).HasMaxLength(200);
            b.Property(x => x.Barcode).HasMaxLength(128);
            b.Property(x => x.HsnCode).HasMaxLength(32);
            b.HasIndex(x => x.Code);
            b.HasIndex(x => x.Barcode);
            b.HasIndex(x => x.SyncVersion);
            b.HasIndex(x => new { x.BranchId, x.IsActive, x.Name });
            b.HasIndex(x => new { x.CategoryId, x.BrandId });
            b.HasIndex(x => x.HsnCode);
            b.Property(x => x.PurchaseRate).HasPrecision(18, 4);
            b.Property(x => x.SalesRate).HasPrecision(18, 4);
            b.Property(x => x.WholesaleRate).HasPrecision(18, 4);
            b.Property(x => x.MinimumRate).HasPrecision(18, 4);
            b.Property(x => x.Mrp).HasPrecision(18, 4);
            b.Property(x => x.LandingCost).HasPrecision(18, 4);
            b.Property(x => x.CigaretteCessPerUnit).HasPrecision(18, 4);
            b.Property(x => x.CigaretteCessPercent).HasPrecision(9, 4);
            b.Property(x => x.ReorderLevel).HasPrecision(18, 4);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<LedgerGroup>(b =>
        {
            b.Property(x => x.Code).HasMaxLength(64);
            b.Property(x => x.HierarchyPath).HasMaxLength(256);
            b.HasIndex(x => x.Code);
            b.HasIndex(x => new { x.ParentGroupId, x.SortOrder });
            b.HasIndex(x => new { x.Nature, x.AffectsGrossProfit });
            b.HasIndex(x => x.HierarchyPath);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<Ledger>(b =>
        {
            b.Property(x => x.Code).HasMaxLength(64);
            b.Property(x => x.Name).HasMaxLength(200);
            b.HasIndex(x => x.Code);
            b.HasIndex(x => new { x.LedgerGroupId, x.IsActive });
            b.HasIndex(x => x.Name);
            b.Property(x => x.OpeningBalance).HasPrecision(18, 2);
            b.Property(x => x.CreditLimit).HasPrecision(18, 2);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<Customer>(b =>
        {
            b.Property(x => x.Code).HasMaxLength(64);
            b.Property(x => x.Name).HasMaxLength(200);
            b.Property(x => x.Phone).HasMaxLength(32);
            b.Property(x => x.WhatsAppNumber).HasMaxLength(32);
            b.HasIndex(x => x.Code);
            b.HasIndex(x => new { x.IsActive, x.Name });
            b.HasIndex(x => x.Phone);
            b.HasIndex(x => x.LedgerId);
            b.Property(x => x.CreditLimit).HasPrecision(18, 2);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<Supplier>(b =>
        {
            b.Property(x => x.Code).HasMaxLength(64);
            b.Property(x => x.Name).HasMaxLength(200);
            b.Property(x => x.Phone).HasMaxLength(32);
            b.HasIndex(x => x.Code);
            b.HasIndex(x => new { x.IsActive, x.Name });
            b.HasIndex(x => x.LedgerId);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<CostCentre>().HasQueryFilter(x => !x.IsDeleted);
        modelBuilder.Entity<AnalyticsCentre>(b => { b.Property(x => x.Code).HasMaxLength(32); b.HasIndex(x => x.Code); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<StateMaster>(b => { b.Property(x => x.Code).HasMaxLength(16); b.HasIndex(x => x.Code); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<DistrictMaster>(b => { b.Property(x => x.Code).HasMaxLength(32); b.Property(x => x.Name).HasMaxLength(160); b.HasIndex(x => new { x.StateId, x.Name }); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<AreaMaster>(b => { b.Property(x => x.Code).HasMaxLength(32); b.HasIndex(x => x.Code); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<RouteMaster>(b => { b.Property(x => x.Code).HasMaxLength(32); b.Property(x => x.Name).HasMaxLength(160); b.HasIndex(x => new { x.AreaId, x.Name }); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<CustomerTypeMaster>(b => { b.Property(x => x.Code).HasMaxLength(32); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<SalesAgent>(b => { b.Property(x => x.Code).HasMaxLength(32); b.Property(x => x.AgentType).HasMaxLength(32); b.HasIndex(x => x.Code); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<CurrencyMaster>(b => { b.Property(x => x.Code).HasMaxLength(16); b.Property(x => x.Symbol).HasMaxLength(16); b.Property(x => x.ExchangeRate).HasPrecision(18, 6); b.HasIndex(x => x.Code); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<BankMaster>(b => { b.Property(x => x.Code).HasMaxLength(32); b.Property(x => x.IfscCode).HasMaxLength(24); b.Property(x => x.AccountNumber).HasMaxLength(64); b.HasIndex(x => x.Code); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<DriverMaster>(b => { b.Property(x => x.Code).HasMaxLength(32); b.HasIndex(x => x.Code); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<VehicleMaster>(b => { b.Property(x => x.VehicleNumber).HasMaxLength(32); b.HasIndex(x => x.VehicleNumber); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<CouponMaster>(b => { b.Property(x => x.Code).HasMaxLength(64); b.HasIndex(x => x.Code); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<LoyaltyPointSetting>().HasQueryFilter(x => !x.IsDeleted);
        modelBuilder.Entity<PosTerminalDevice>(b => { b.Property(x => x.Code).HasMaxLength(32); b.HasIndex(x => new { x.BranchId, x.Code }); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<PrinterConfig>(b => { b.Property(x => x.Code).HasMaxLength(32); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<ItemDiscountGroup>(b => { b.Property(x => x.Code).HasMaxLength(32); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<ItemMaterialType>(b => { b.Property(x => x.Code).HasMaxLength(32); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<ItemQuantityPriceSlab>(b => { b.Property(x => x.SlabType).HasMaxLength(32); b.HasIndex(x => new { x.ItemId, x.IsActive }); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<ItemAlternateMapping>(b => { b.Property(x => x.MappingType).HasMaxLength(32); b.HasIndex(x => new { x.ItemId, x.MappingType }); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<ItemMedia>(b => { b.Property(x => x.MediaKind).HasMaxLength(32); b.HasIndex(x => new { x.ItemId, x.MediaKind }); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<ItemFeatureValue>(b => { b.HasIndex(x => x.ItemId); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<ProductionStage>(b => { b.Property(x => x.Code).HasMaxLength(32); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<ProductionStatusMaster>(b => { b.Property(x => x.Code).HasMaxLength(32); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<ProductionFieldLabel>(b => { b.Property(x => x.Code).HasMaxLength(32); b.HasQueryFilter(x => !x.IsDeleted); });
        modelBuilder.Entity<Transporter>().HasQueryFilter(x => !x.IsDeleted);
        modelBuilder.Entity<ItemCategory>().HasQueryFilter(x => !x.IsDeleted);
        modelBuilder.Entity<ItemSubCategory>().HasQueryFilter(x => !x.IsDeleted);
        modelBuilder.Entity<ItemType>().HasQueryFilter(x => !x.IsDeleted);
        modelBuilder.Entity<UnitOfMeasure>().HasQueryFilter(x => !x.IsDeleted);
        modelBuilder.Entity<Brand>().HasQueryFilter(x => !x.IsDeleted);
        modelBuilder.Entity<ItemColour>().HasQueryFilter(x => !x.IsDeleted);
        modelBuilder.Entity<ItemSize>().HasQueryFilter(x => !x.IsDeleted);
        modelBuilder.Entity<ItemDesign>().HasQueryFilter(x => !x.IsDeleted);
        modelBuilder.Entity<ItemRack>().HasQueryFilter(x => !x.IsDeleted);

        // Governance & Transactions + Composite Indexes
        modelBuilder.Entity<ApprovalRule>(b =>
        {
            b.HasIndex(x => new { x.TransactionKind, x.BranchId, x.IsActive });
            b.Property(x => x.AutoApproveBelowAmount).HasPrecision(18, 2);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<ApprovalRecord>(b =>
        {
            b.HasIndex(x => new { x.Status, x.BranchId, x.TransactionKind });
            b.HasIndex(x => new { x.TransactionKind, x.DocumentId });
            b.Property(x => x.DocumentAmount).HasPrecision(18, 2);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<ItemStockBalance>(b =>
        {
            b.Property(x => x.BatchNo).HasMaxLength(64);
            b.HasIndex(x => new { x.BranchId, x.GodownId, x.ItemId, x.BatchNo }).IsUnique();
            b.HasIndex(x => new { x.BranchId, x.ItemId, x.ExpiryDate });
            b.Property(x => x.AvailableQuantity).HasPrecision(18, 4);
            b.Property(x => x.AverageCost).HasPrecision(18, 4);
            b.Property(x => x.BatchMrp).HasPrecision(18, 4);
            b.Property(x => x.BatchSalesRate).HasPrecision(18, 4);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<LedgerBalance>(b =>
        {
            b.HasIndex(x => new { x.BranchId, x.FinancialYearId, x.LedgerId }).IsUnique();
            b.Property(x => x.TotalDebit).HasPrecision(18, 2);
            b.Property(x => x.TotalCredit).HasPrecision(18, 2);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<BillAgeing>(b =>
        {
            b.Property(x => x.AgeingType).HasMaxLength(32);
            b.Property(x => x.SourceType).HasMaxLength(32);
            b.HasIndex(x => new { x.BranchId, x.PartyLedgerId, x.IsFullySettled });
            b.HasIndex(x => new { x.BranchId, x.AgeingType, x.DueDate, x.IsFullySettled });
            b.HasIndex(x => new { x.SourceType, x.SourceDocumentId });
            b.Property(x => x.BillAmount).HasPrecision(18, 2);
            b.Property(x => x.SettledAmount).HasPrecision(18, 2);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<SalesOrder>(b =>
        {
            b.Property(x => x.OrderNumber).HasMaxLength(64);
            b.Property(x => x.Status).HasMaxLength(32);
            b.HasIndex(x => new { x.BranchId, x.OrderDate });
            b.HasIndex(x => new { x.BranchId, x.CustomerId, x.OrderDate });
            b.HasIndex(x => x.OrderNumber);
            b.HasIndex(x => x.Status);
            b.Property(x => x.GrandTotal).HasPrecision(18, 2);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<SalesOrderLine>(b =>
        {
            b.HasIndex(x => new { x.SalesOrderId, x.ItemId });
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<SalesInvoice>(b =>
        {
            b.Property(x => x.InvoiceNumber).HasMaxLength(64);
            b.HasIndex(x => new { x.BranchId, x.InvoiceDate });
            b.HasIndex(x => new { x.BranchId, x.CustomerId, x.InvoiceDate });
            b.HasIndex(x => new { x.FinancialYearId, x.InvoiceDate });
            b.HasIndex(x => x.InvoiceNumber);
            b.HasIndex(x => new { x.IsPosted, x.ApprovalStatus });
            b.Property(x => x.GrandTotal).HasPrecision(18, 2);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<SalesInvoiceLine>(b =>
        {
            b.HasIndex(x => new { x.SalesInvoiceId, x.ItemId });
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<PurchaseInvoice>(b =>
        {
            b.Property(x => x.BillNumber).HasMaxLength(64);
            b.HasIndex(x => new { x.BranchId, x.BillDate });
            b.HasIndex(x => new { x.BranchId, x.SupplierId, x.BillDate });
            b.HasIndex(x => new { x.FinancialYearId, x.BillDate });
            b.HasIndex(x => x.BillNumber);
            b.Property(x => x.GrandTotal).HasPrecision(18, 2);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<PurchaseInvoiceLine>(b =>
        {
            b.HasIndex(x => new { x.PurchaseInvoiceId, x.ItemId });
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<Voucher>(b =>
        {
            b.Property(x => x.VoucherNumber).HasMaxLength(64);
            b.HasIndex(x => new { x.BranchId, x.VoucherDate, x.VoucherType });
            b.HasIndex(x => new { x.BranchId, x.FinancialYearId, x.VoucherDate });
            b.HasIndex(x => x.VoucherNumber);
            b.HasIndex(x => new { x.IsPosted, x.ApprovalStatus });
            b.Property(x => x.TotalAmount).HasPrecision(18, 2);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<VoucherLine>(b =>
        {
            b.HasIndex(x => new { x.VoucherId, x.LedgerId });
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<ItemLedgerEntry>(b =>
        {
            b.Property(x => x.BatchNo).HasMaxLength(64);
            b.Property(x => x.SourceType).HasMaxLength(48);
            b.HasIndex(x => new { x.BranchId, x.ItemId, x.TransactionDate });
            b.HasIndex(x => new { x.BranchId, x.GodownId, x.ItemId, x.BatchNo, x.TransactionDate });
            b.HasIndex(x => new { x.SourceType, x.SourceDocumentId });
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<LedgerEntry>(b =>
        {
            b.Property(x => x.SourceType).HasMaxLength(48);
            b.Property(x => x.SourceDocumentNumber).HasMaxLength(64);
            b.Property(x => x.BankStatementRef).HasMaxLength(64);
            b.HasIndex(x => new { x.BranchId, x.PostingDate, x.LedgerId });
            b.HasIndex(x => new { x.LedgerId, x.PostingDate });
            b.HasIndex(x => new { x.LedgerId, x.PostingDate, x.BankClearedDate });
            b.HasIndex(x => new { x.SourceType, x.SourceDocumentId });
            b.HasIndex(x => new { x.CostCentreId, x.PostingDate });
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<BillAgeingAllocation>(b =>
        {
            b.HasIndex(x => new { x.VoucherId, x.BillAgeingId });
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<ShoppingToken>(b =>
        {
            b.Property(x => x.TokenCode).HasMaxLength(64);
            b.Property(x => x.RfidBasketCode).HasMaxLength(64);
            b.Property(x => x.CustomerPhone).HasMaxLength(32);
            b.HasIndex(x => new { x.BranchId, x.TokenCode }).IsUnique();
            b.HasIndex(x => new { x.BranchId, x.Status, x.BusinessDate });
            b.HasIndex(x => x.RfidBasketCode);
            b.HasIndex(x => x.CustomerPhone);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<ShoppingTokenLine>(b =>
        {
            b.Property(x => x.ClientCorrelationId).HasMaxLength(128);
            b.Property(x => x.FloorCode).HasMaxLength(32);
            b.HasIndex(x => new { x.ShoppingTokenId, x.ClientCorrelationId });
            b.HasIndex(x => new { x.ShoppingTokenId, x.FloorCode, x.BilledQuantity });
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<StockTransfer>(b =>
        {
            b.Property(x => x.TransferNumber).HasMaxLength(64);
            b.HasIndex(x => new { x.BranchId, x.TargetBranchId, x.TransferDate });
            b.HasIndex(x => x.TransferNumber);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<StockTransferLine>(b =>
        {
            b.HasIndex(x => new { x.StockTransferId, x.ItemId });
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<BillOfMaterial>(b =>
        {
            b.Property(x => x.Code).HasMaxLength(64);
            b.HasIndex(x => x.Code);
            b.HasIndex(x => x.FinishedItemId);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<BomMaterialLine>(b =>
        {
            b.HasIndex(x => x.BillOfMaterialId);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<BomOverheadLine>(b =>
        {
            b.HasIndex(x => x.BillOfMaterialId);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<ProductionEntry>(b =>
        {
            b.Property(x => x.EntryNumber).HasMaxLength(64);
            b.HasIndex(x => new { x.BranchId, x.ProductionDate });
            b.HasIndex(x => x.EntryNumber);
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<FyOpeningBalanceSnapshot>(b =>
        {
            b.HasIndex(x => new { x.FinancialYearId, x.LedgerId, x.BranchId });
            b.Property(x => x.OpeningDebit).HasPrecision(18, 2);
            b.Property(x => x.OpeningCredit).HasPrecision(18, 2);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<FyOpeningStockSnapshot>(b =>
        {
            b.Property(x => x.BatchNo).HasMaxLength(64);
            b.HasIndex(x => new { x.FinancialYearId, x.BranchId, x.GodownId, x.ItemId, x.BatchNo });
            b.Property(x => x.OpeningQuantity).HasPrecision(18, 4);
            b.Property(x => x.UnitCost).HasPrecision(18, 4);
            b.Property(x => x.TotalValue).HasPrecision(18, 2);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<ChequeRegisterEntry>(b =>
        {
            b.Property(x => x.ChequeNumber).HasMaxLength(64);
            b.HasIndex(x => new { x.BranchId, x.Status, x.ChequeDate });
            b.HasIndex(x => new { x.BankLedgerId, x.Status });
            b.HasIndex(x => x.ChequeNumber);
            b.Property(x => x.Amount).HasPrecision(18, 2);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<StockAdjustment>(b =>
        {
            b.Property(x => x.AdjustmentNumber).HasMaxLength(64);
            b.HasIndex(x => new { x.BranchId, x.Kind, x.AdjustmentDate });
            b.HasIndex(x => x.AdjustmentNumber);
            b.Property(x => x.TotalValue).HasPrecision(18, 2);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<StockAdjustmentLine>(b =>
        {
            b.HasIndex(x => new { x.StockAdjustmentId, x.ItemId });
            b.HasQueryFilter(x => !x.IsDeleted);
        });

        // Batch #4 Tables + Mandatory Bounded Indexes
        modelBuilder.Entity<SalesQuotation>(b =>
        {
            b.Property(x => x.QuotationNumber).HasMaxLength(64);
            b.Property(x => x.Status).HasMaxLength(32);
            b.HasIndex(x => new { x.BranchId, x.QuotationDate });
            b.HasIndex(x => new { x.BranchId, x.CustomerId, x.Status });
            b.HasIndex(x => x.QuotationNumber);
            b.Property(x => x.GrandTotal).HasPrecision(18, 2);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<SalesQuotationLine>(b =>
        {
            b.HasIndex(x => new { x.SalesQuotationId, x.ItemId });
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<DeliveryNote>(b =>
        {
            b.Property(x => x.DeliveryNumber).HasMaxLength(64);
            b.Property(x => x.Status).HasMaxLength(32);
            b.HasIndex(x => new { x.BranchId, x.DeliveryDate });
            b.HasIndex(x => new { x.BranchId, x.CustomerId, x.Status });
            b.HasIndex(x => x.DeliveryNumber);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<DeliveryNoteLine>(b =>
        {
            b.HasIndex(x => new { x.DeliveryNoteId, x.ItemId });
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<Loadsheet>(b =>
        {
            b.Property(x => x.LoadsheetNumber).HasMaxLength(64);
            b.Property(x => x.Status).HasMaxLength(32);
            b.HasIndex(x => new { x.BranchId, x.DispatchDate, x.Status });
            b.HasIndex(x => x.LoadsheetNumber);
            b.Property(x => x.TotalLoadValue).HasPrecision(18, 2);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<LoadsheetInvoiceLink>(b =>
        {
            b.HasIndex(x => new { x.LoadsheetId, x.SalesInvoiceId });
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<ProductionProcessType>(b =>
        {
            b.Property(x => x.Code).HasMaxLength(32);
            b.HasIndex(x => x.Code).IsUnique();
            b.HasIndex(x => new { x.IsActive, x.SequenceOrder });
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<ProductionGrade>(b =>
        {
            b.Property(x => x.Code).HasMaxLength(32);
            b.HasIndex(x => x.Code).IsUnique();
            b.HasIndex(x => x.IsActive);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<ProductionJobCard>(b =>
        {
            b.Property(x => x.JobCardNumber).HasMaxLength(64);
            b.Property(x => x.StageName).HasMaxLength(48);
            b.Property(x => x.Status).HasMaxLength(32);
            b.HasIndex(x => new { x.BranchId, x.Status, x.ScheduledDate });
            b.HasIndex(x => x.JobCardNumber);
            b.HasIndex(x => x.BillOfMaterialId);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<MaterialIssue>(b =>
        {
            b.Property(x => x.IssueNumber).HasMaxLength(64);
            b.HasIndex(x => new { x.BranchId, x.IssueDate });
            b.HasIndex(x => x.JobCardId);
            b.HasIndex(x => x.IssueNumber);
            b.Property(x => x.TotalCost).HasPrecision(18, 2);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<MaterialIssueLine>(b =>
        {
            b.HasIndex(x => new { x.MaterialIssueId, x.RawItemId });
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<PriceList>(b =>
        {
            b.Property(x => x.Code).HasMaxLength(64);
            b.Property(x => x.ScopeType).HasMaxLength(32);
            b.HasIndex(x => x.Code).IsUnique();
            b.HasIndex(x => new { x.ScopeType, x.CustomerId, x.CategoryId, x.IsActive });
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<PriceListItem>(b =>
        {
            b.HasIndex(x => new { x.PriceListId, x.ItemId, x.MinimumQuantity });
            b.Property(x => x.Rate).HasPrecision(18, 4);
            b.Property(x => x.DiscountPercent).HasPrecision(9, 4);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<ItemUnitConversion>(b =>
        {
            b.Property(x => x.SecondaryBarcode).HasMaxLength(128);
            b.HasIndex(x => new { x.ItemId, x.SecondaryUnitId }).IsUnique();
            b.HasIndex(x => x.SecondaryBarcode);
            b.Property(x => x.ConversionFactorToBase).HasPrecision(18, 4);
            b.Property(x => x.OverrideSalesRate).HasPrecision(18, 4);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<KitBundle>(b =>
        {
            b.Property(x => x.Code).HasMaxLength(64);
            b.HasIndex(x => x.Code).IsUnique();
            b.HasIndex(x => x.IsActive);
            b.Property(x => x.BundleSalesRate).HasPrecision(18, 4);
            b.HasQueryFilter(x => !x.IsDeleted);
        });
        modelBuilder.Entity<KitBundleItem>(b =>
        {
            b.HasIndex(x => new { x.KitBundleId, x.ComponentItemId });
            b.Property(x => x.QuantityPerKit).HasPrecision(18, 4);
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
