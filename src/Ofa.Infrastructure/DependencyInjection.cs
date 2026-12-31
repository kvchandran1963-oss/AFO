using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Ofa.Application.Abstractions;
using Ofa.Common.Time;
using Ofa.Infrastructure.Persistence;
using Ofa.Infrastructure.Services;
using Ofa.Infrastructure.Tenancy;

namespace Ofa.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddOfaInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IClock, SystemUtcClock>();
        services.AddMemoryCache();

        var tenancySection = configuration.GetSection("Tenancy");
        var useInMemory = bool.TryParse(tenancySection["UseInMemoryForDevelopment"], out var parsedInMem) && parsedInMem;
        services.Configure<TenancyOptions>(opt =>
        {
            opt.UseInMemoryForDevelopment = useInMemory;
            if (!string.IsNullOrWhiteSpace(tenancySection["MasterKey"])) opt.MasterKey = tenancySection["MasterKey"]!;
            if (!string.IsNullOrWhiteSpace(tenancySection["DefaultTenantServer"])) opt.DefaultTenantServer = tenancySection["DefaultTenantServer"]!;
            if (int.TryParse(tenancySection["DefaultTenantPort"], out var port)) opt.DefaultTenantPort = port;
            if (!string.IsNullOrWhiteSpace(tenancySection["DefaultTenantUsername"])) opt.DefaultTenantUsername = tenancySection["DefaultTenantUsername"]!;
            if (tenancySection["DefaultTenantPassword"] is not null) opt.DefaultTenantPassword = tenancySection["DefaultTenantPassword"]!;
        });
        var masterConn = configuration.GetConnectionString("MasterDb");

        if (useInMemory || string.IsNullOrWhiteSpace(masterConn))
        {
            services.AddDbContext<MasterDbContext>(opt => opt
                .UseInMemoryDatabase("ofa_master_dev")
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        }
        else
        {
            services.AddDbContext<MasterDbContext>(opt =>
                opt.UseMySql(masterConn, ServerVersion.AutoDetect(masterConn), mySql =>
                    mySql.EnableRetryOnFailure(3)));
        }

        services.AddScoped<ITenantConnectionResolver, TenantConnectionResolver>();
        services.AddSingleton<TenantProvisioningQueue>();
        services.AddScoped<ITenantProvisioningService, TenantProvisioningService>();

        // TenantDbContext resolved per-request using async TenantResolutionMiddleware output
        services.AddDbContext<TenantDbContext>((sp, opt) =>
        {
            var tenantContext = sp.GetRequiredService<ITenantContext>();
            var resolver = sp.GetRequiredService<ITenantConnectionResolver>();
            var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<TenancyOptions>>().Value;

            if (options.UseInMemoryForDevelopment || string.IsNullOrWhiteSpace(masterConn))
            {
                var key = string.IsNullOrWhiteSpace(tenantContext.TenantKey) ? "demo" : tenantContext.TenantKey;
                opt.UseInMemoryDatabase($"ofa_tenant_{key}")
                   .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning));
                return;
            }

            if (EF.IsDesignTime)
            {
                opt.UseMySql(
                    "Server=localhost;Port=3306;Database=ofa_tenant_template;Uid=root;Pwd=;",
                    new MySqlServerVersion(new Version(8, 0, 36)),
                    mySql => mySql.MigrationsAssembly(typeof(TenantDbContext).Assembly.FullName));
                return;
            }

            if (string.IsNullOrWhiteSpace(tenantContext.TenantKey))
                throw new InvalidOperationException("Tenant header 'X-Tenant-Key' is required for tenant database access.");

            var conn = sp.GetRequiredService<TenantResolutionState>().ResolvedConnectionString
                ?? throw new InvalidOperationException($"Tenant '{tenantContext.TenantKey}' connection was not resolved.");

            opt.UseMySql(conn, ServerVersion.AutoDetect(conn), mySql => mySql.EnableRetryOnFailure(3));
        });

        services.AddScoped<TenantResolutionState>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantResolutionState>());

        services.AddScoped<IEntitlementsService, EntitlementsService>();
        services.AddScoped<ISettingsService, SettingsService>();
        services.AddScoped<IDocumentNumberingService, DocumentNumberingService>();
        services.AddScoped<IBranchSyncEngine, BranchSyncEngine>();
        services.AddScoped<IBarcodeService, BarcodeService>();
        services.AddScoped<IGstComplianceService, GstComplianceService>();
        services.AddScoped<IMasterSyncService, MasterSyncService>();
        services.AddScoped<IApprovalService, ApprovalService>();
        services.AddScoped<IPostingService, PostingService>();
        services.AddScoped<IBatchStockService, BatchStockService>();
        services.AddScoped<ITransactionService, TransactionService>();
        services.AddScoped<IPdfPurchaseParserService, PdfPurchaseParserService>();
        services.AddScoped<IAccountingReportsService, AccountingReportsService>();
        services.AddScoped<IFinancialControlService, FinancialControlService>();
        services.AddScoped<ISupermarketTokenService, SupermarketTokenService>();
        services.AddScoped<IOperationsService, OperationsService>();
        services.AddScoped<ICommercialAndProductionExtrasService, CommercialAndProductionExtrasService>();

        return services;
    }
}

public sealed class TenantResolutionState : ITenantContext
{
    public string? TenantKey { get; set; }
    public long? UserId { get; set; }
    public long? BranchId { get; set; }
    public long? GodownId { get; set; }
    public bool IsSuperAdmin { get; set; }
    public string? ResolvedConnectionString { get; set; }
}
