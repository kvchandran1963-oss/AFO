using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Ofa.Api.Controllers;
using Ofa.Application.DTOs;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Master;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure;
using Ofa.Infrastructure.Persistence;
using Ofa.Infrastructure.Services;
using Ofa.Infrastructure.Tenancy;
using Xunit;

namespace Ofa.UnitTests;

public sealed class GstCompliancePermissionAndVaultTests
{
    private static async Task<(MasterDbContext Master, TenantDbContext Tenant, GstComplianceService Service, EntitlementsService Entitlements, SettingsService Settings)> CreateEnvAsync(
        bool grantTenantEInvoiceFeature)
    {
        var clock = new SystemUtcClock();
        var mOpt = new DbContextOptionsBuilder<MasterDbContext>().UseInMemoryDatabase($"m_gst_{Guid.NewGuid()}").Options;
        var tOpt = new DbContextOptionsBuilder<TenantDbContext>().UseInMemoryDatabase($"t_gst_{Guid.NewGuid()}").Options;

        var master = new MasterDbContext(mOpt, clock);
        var db = new TenantDbContext(tOpt, clock);

        var modGst = new AppModule { Key = "gst", Name = "GST" };
        var tenant = new Tenant { TenantKey = "gst-co", CompanyName = "GST Trading", Status = TenantStatus.Active };
        var pkg = new Package { Code = "STD", Name = "Standard", Kind = PackageKind.BasePlan, IsActive = true };
        master.AppModules.Add(modGst);
        master.Tenants.Add(tenant);
        master.Packages.Add(pkg);
        await master.SaveChangesAsync();

        master.PackageModules.Add(new PackageModule { PackageId = pkg.Id, AppModuleId = modGst.Id });
        master.TenantSubscriptions.Add(new TenantSubscription { TenantId = tenant.Id, PackageId = pkg.Id, StartsAtUtc = clock.UtcNow.AddDays(-1), IsActive = true });
        if (grantTenantEInvoiceFeature)
            master.PackageFeatures.Add(new PackageFeature { PackageId = pkg.Id, FeatureKey = "gst.einvoice", IsEnabled = true });
        await master.SaveChangesAsync();

        db.Roles.AddRange(
            new Role { Code = "ADMIN", Name = "Admin", IsSystemRole = true },
            new Role { Code = "BILLING", Name = "Billing Clerk" });
        await db.SaveChangesAsync();

        db.Users.AddRange(
            new User { Username = "owner", FullName = "Owner", PasswordHash = "x", PasswordSalt = "y", RoleId = 1, IsActive = true },
            new User { Username = "clerk", FullName = "Clerk", PasswordHash = "x", PasswordSalt = "y", RoleId = 2, IsActive = true });
        await db.SaveChangesAsync();

        var opts = Options.Create(new TenancyOptions { MasterKey = "12345678901234567890123456789012", UseInMemoryForDevelopment = true });
        var svc = new GstComplianceService(db, opts, clock);
        var ent = new EntitlementsService(master, new MemoryCache(new MemoryCacheOptions()), clock);
        var setSvc = new SettingsService(db, master, new TenantResolutionState { TenantKey = "gst-co", UserId = 1, BranchId = 1 });

        return (master, db, svc, ent, setSvc);
    }

    [Fact]
    public async Task LockedTenant_SeesFeatureLocked_AndGets403_WhenSavingApiKeys()
    {
        var (master, db, svc, ent, setSvc) = await CreateEnvAsync(grantTenantEInvoiceFeature: false);
        await using var _ = master;
        await using var __ = db;

        var ctx = new TenantResolutionState { TenantKey = "gst-co", UserId = 1, BranchId = 1 };
        var ctrl = new GstComplianceController(db, svc, ent, setSvc, ctx);

        var statusRes = await ctrl.GetStatus(1, CancellationToken.None);
        var okStatus = Assert.IsType<OkObjectResult>(statusRes.Result);
        var payload = Assert.IsType<Ofa.Common.Models.ApiResponse<GstPermissionStatusDto>>(okStatus.Value);
        Assert.False(payload.Data!.EInvoiceEntitled);
        Assert.False(payload.Data.CanConfigureKeys);

        var saveRes = await ctrl.SaveConfig(new SaveGstConfigRequest(null, "NIC", "Sandbox", "32AABCU9603R1ZM", "key12345", "sec12345", null, null, true), CancellationToken.None);
        var forbidden = Assert.IsType<ObjectResult>(saveRes.Result);
        Assert.Equal(StatusCodes.Status403Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task EntitledTenant_EncryptsApiKeySecret_MasksResponse_AndRestrictsStaffWithoutPermission()
    {
        var (master, db, svc, ent, setSvc) = await CreateEnvAsync(grantTenantEInvoiceFeature: true);
        await using var _ = master;
        await using var __ = db;

        // Owner (userId=1, ADMIN) can configure encrypted API key & secret
        var ownerCtx = new TenantResolutionState { TenantKey = "gst-co", UserId = 1, BranchId = 1 };
        var ownerCtrl = new GstComplianceController(db, svc, ent, setSvc, ownerCtx);
        var saveRes = await ownerCtrl.SaveConfig(new SaveGstConfigRequest(null, "NIC", "Sandbox", "32AABCU9603R1ZM", "MYKEY_ABCD", "MYSECRET_XYZ", "irpuser", "irppass", true), CancellationToken.None);
        var okSave = Assert.IsType<OkObjectResult>(saveRes.Result);
        var summary = Assert.IsType<Ofa.Common.Models.ApiResponse<GstComplianceConfigSummaryDto>>(okSave.Value).Data!;

        Assert.True(summary.HasApiKey);
        Assert.True(summary.HasApiSecret);
        Assert.EndsWith("ABCD", summary.MaskedApiKey);
        Assert.DoesNotContain("MYKEY_", summary.MaskedApiKey);

        // Verify database holds encrypted ciphertext, NOT plaintext secret
        var dbRow = await db.GstComplianceConfigs.FirstAsync();
        Assert.DoesNotContain("MYSECRET_XYZ", dbRow.EncryptedClientSecret);
        Assert.DoesNotContain("MYKEY_ABCD", dbRow.EncryptedClientId);

        // Billing Clerk (userId=2) WITHOUT configure_keys permission gets 403 on SaveConfig and sees CanConfigureKeys=false
        var clerkCtx = new TenantResolutionState { TenantKey = "gst-co", UserId = 2, BranchId = 1 };
        var clerkCtrl = new GstComplianceController(db, svc, ent, setSvc, clerkCtx);
        var clerkStatus = Assert.IsType<Ofa.Common.Models.ApiResponse<GstPermissionStatusDto>>(
            Assert.IsType<OkObjectResult>((await clerkCtrl.GetStatus(1, CancellationToken.None)).Result).Value).Data!;
        Assert.True(clerkStatus.EInvoiceEntitled);
        Assert.False(clerkStatus.CanConfigureKeys);
        Assert.False(clerkStatus.CanGenerateIrn);

        var clerkSave = await clerkCtrl.SaveConfig(new SaveGstConfigRequest(null, "NIC", "Sandbox", "32AABCU9603R1ZM", "hack", "hack", null, null, true), CancellationToken.None);
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(clerkSave.Result).StatusCode);

        // Company Admin grants clerk `generate_irn` ONLY (still not `configure_keys`) -> IRN allowed, key edit still 403
        db.UserMenuPermissions.Add(new UserMenuPermission { UserId = 2, MenuKey = "gst.einvoice", ActionKey = "generate_irn", IsGranted = true });
        await db.SaveChangesAsync();

        var updatedClerkStatus = Assert.IsType<Ofa.Common.Models.ApiResponse<GstPermissionStatusDto>>(
            Assert.IsType<OkObjectResult>((await clerkCtrl.GetStatus(1, CancellationToken.None)).Result).Value).Data!;
        Assert.False(updatedClerkStatus.CanConfigureKeys);
        Assert.True(updatedClerkStatus.CanGenerateIrn);
    }
}
