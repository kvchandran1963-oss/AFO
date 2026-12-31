using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Ofa.Application.Abstractions;
using Ofa.Common.Security;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Tenancy;

public sealed class TenancyOptions
{
    public string MasterKey { get; set; } = "OFA_DEV_MASTER_KEY_CHANGE_IN_PRODUCTION";
    public string DefaultTenantServer { get; set; } = "localhost";
    public int DefaultTenantPort { get; set; } = 3306;
    public string DefaultTenantUsername { get; set; } = "root";
    public string DefaultTenantPassword { get; set; } = "";
    public bool UseInMemoryForDevelopment { get; set; }
}

/// <summary>
/// Resolves tenant MySQL/InMemory connection strings asynchronously with IMemoryCache,
/// eliminating synchronous constructor DB lookups from Strucrure.
/// </summary>
public sealed class TenantConnectionResolver : ITenantConnectionResolver
{
    private readonly MasterDbContext _masterDb;
    private readonly IMemoryCache _cache;
    private readonly TenancyOptions _options;

    public TenantConnectionResolver(
        MasterDbContext masterDb,
        IMemoryCache cache,
        IOptions<TenancyOptions> options)
    {
        _masterDb = masterDb;
        _cache = cache;
        _options = options.Value;
    }

    public async Task<string?> ResolveConnectionStringAsync(string tenantKey, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(tenantKey)) return null;
        var normalized = tenantKey.Trim().ToLowerInvariant();
        var cacheKey = $"tenant:conn:{normalized}";

        if (_cache.TryGetValue(cacheKey, out string? cached))
            return cached;

        var tenant = await _masterDb.Tenants
            .AsNoTracking()
            .Include(t => t.DataStore)
            .FirstOrDefaultAsync(t => t.TenantKey == normalized && t.Status == TenantStatus.Active, ct);

        if (tenant?.DataStore is null) return null;

        var user = AesEncryptionHelper.Decrypt(tenant.DataStore.EncryptedUsername, _options.MasterKey);
        var pass = AesEncryptionHelper.Decrypt(tenant.DataStore.EncryptedPassword, _options.MasterKey);
        var conn = $"Server={tenant.DataStore.Server};Port={tenant.DataStore.Port};Database={tenant.DataStore.DatabaseName};Uid={user};Pwd={pass};AllowPublicKeyRetrieval=True;SslMode=Preferred;";

        _cache.Set(cacheKey, conn, TimeSpan.FromMinutes(10));
        return conn;
    }

    public void Invalidate(string tenantKey)
    {
        if (!string.IsNullOrWhiteSpace(tenantKey))
            _cache.Remove($"tenant:conn:{tenantKey.Trim().ToLowerInvariant()}");
    }
}
