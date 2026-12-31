using System.Text.Json;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Application.Settings;
using Ofa.Common.Security;
using Ofa.Common.Time;
using Ofa.Domain.Entities.Master;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Tenancy;

public sealed class TenantProvisioningQueue
{
    private readonly Channel<ProvisioningWorkItem> _channel = Channel.CreateUnbounded<ProvisioningWorkItem>();
    public ValueTask EnqueueAsync(ProvisioningWorkItem item, CancellationToken ct = default) => _channel.Writer.WriteAsync(item, ct);
    public IAsyncEnumerable<ProvisioningWorkItem> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}

public sealed record ProvisioningWorkItem(
    long TenantId,
    string AdminUsername,
    string AdminFullName,
    string AdminEmail,
    string AdminPassword);

public sealed class TenantProvisioningService : ITenantProvisioningService
{
    private readonly MasterDbContext _masterDb;
    private readonly TenantProvisioningQueue _queue;
    private readonly TenancyOptions _options;
    private readonly IClock _clock;

    public TenantProvisioningService(
        MasterDbContext masterDb,
        TenantProvisioningQueue queue,
        IOptions<TenancyOptions> options,
        IClock clock)
    {
        _masterDb = masterDb;
        _queue = queue;
        _options = options.Value;
        _clock = clock;
    }

    public async Task<long> EnqueueTenantCreationAsync(CreateTenantRequest request, CancellationToken ct = default)
    {
        var key = request.TenantKey.Trim().ToLowerInvariant();
        if (await _masterDb.Tenants.AnyAsync(t => t.TenantKey == key, ct))
            throw new InvalidOperationException($"Tenant key '{key}' already exists.");

        var packageExists = await _masterDb.Packages.AnyAsync(p => p.Id == request.PackageId && p.IsActive, ct);
        if (!packageExists)
            throw new InvalidOperationException($"Package '{request.PackageId}' was not found or is inactive.");

        var dbName = string.IsNullOrWhiteSpace(request.DatabaseName)
            ? $"ofa_tenant_{key.Replace('-', '_')}"
            : request.DatabaseName.Trim();

        var strategy = _masterDb.Database.CreateExecutionStrategy();
        var tenantId = await strategy.ExecuteAsync(async () =>
        {
            await using var tx = _masterDb.Database.IsRelational()
                ? await _masterDb.Database.BeginTransactionAsync(ct)
                : null;

            var tenant = new Tenant
            {
                TenantKey = key,
                CompanyName = request.CompanyName.Trim(),
                CountryCode = request.CountryCode.Trim().ToUpperInvariant(),
                CurrencyCode = request.CurrencyCode.Trim().ToUpperInvariant(),
                AdminEmail = request.AdminEmail.Trim(),
                Status = TenantStatus.Provisioning,
                EntitlementsVersion = 1,
                SettingsVersion = 1
            };
            _masterDb.Tenants.Add(tenant);
            await _masterDb.SaveChangesAsync(ct);

            _masterDb.TenantDataStores.Add(new TenantDataStore
            {
                TenantId = tenant.Id,
                Server = _options.DefaultTenantServer,
                Port = _options.DefaultTenantPort,
                DatabaseName = dbName,
                EncryptedUsername = AesEncryptionHelper.Encrypt(_options.DefaultTenantUsername, _options.MasterKey),
                EncryptedPassword = AesEncryptionHelper.Encrypt(_options.DefaultTenantPassword, _options.MasterKey)
            });

            _masterDb.TenantSubscriptions.Add(new TenantSubscription
            {
                TenantId = tenant.Id,
                PackageId = request.PackageId,
                StartsAtUtc = _clock.UtcNow,
                IsActive = true
            });

            _masterDb.ProvisioningJobs.Add(new ProvisioningJob
            {
                TenantId = tenant.Id,
                State = ProvisioningState.Pending,
                CurrentStep = "Queued"
            });

            if (request.AllowedSettingKeys is not null || request.InitialSettingValues is not null)
            {
                var allowedSet = request.AllowedSettingKeys is not null
                    ? new HashSet<string>(request.AllowedSettingKeys, StringComparer.OrdinalIgnoreCase)
                    : null;

                foreach (var def in SettingsCatalogue.All)
                {
                    var isAllowed = allowedSet is null || allowedSet.Contains(def.Key);
                    string? initialJson = null;
                    if (request.InitialSettingValues is not null && request.InitialSettingValues.TryGetValue(def.Key, out var val) && val is not null)
                    {
                        initialJson = JsonSerializer.Serialize(val);
                    }

                    _masterDb.TenantSettingPolicies.Add(new TenantSettingPolicy
                    {
                        TenantId = tenant.Id,
                        SettingKey = def.Key,
                        IsAllowed = isAllowed,
                        InitialValueJson = initialJson
                    });
                }
            }
            else
            {
                var pkg = await _masterDb.Packages
                    .Include(p => p.Modules).ThenInclude(m => m.AppModule)
                    .Include(p => p.Features)
                    .FirstOrDefaultAsync(p => p.Id == request.PackageId, ct);

                if (pkg is not null)
                {
                    var modSet = pkg.Modules
                        .Where(m => m.AppModule != null)
                        .Select(m => m.AppModule!.Key)
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);

                    var featKeys = pkg.Features.Where(f => f.IsEnabled).Select(f => f.FeatureKey);
                    var (allowedSet, initials) = PackageTierCatalogue.ExtractSettingsPolicyFromFeatures(featKeys, modSet);

                    if (allowedSet is not null || initials.Count > 0)
                    {
                        foreach (var def in SettingsCatalogue.All)
                        {
                            var isAllowed = allowedSet is null || allowedSet.Contains(def.Key);
                            string? initialJson = null;
                            if (initials.TryGetValue(def.Key, out var val) && val is not null)
                            {
                                initialJson = JsonSerializer.Serialize(val);
                            }

                            _masterDb.TenantSettingPolicies.Add(new TenantSettingPolicy
                            {
                                TenantId = tenant.Id,
                                SettingKey = def.Key,
                                IsAllowed = isAllowed,
                                InitialValueJson = initialJson
                            });
                        }
                    }
                }
            }

            await _masterDb.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);

            return tenant.Id;
        });

        await _queue.EnqueueAsync(new ProvisioningWorkItem(
            tenantId,
            request.AdminUsername.Trim(),
            request.AdminFullName.Trim(),
            request.AdminEmail.Trim(),
            request.AdminPassword), ct);

        return tenantId;
    }

    public async Task<ProvisioningJobDto?> GetProvisioningStatusAsync(long tenantId, CancellationToken ct = default)
    {
        var job = await _masterDb.ProvisioningJobs
            .AsNoTracking()
            .OrderByDescending(j => j.Id)
            .FirstOrDefaultAsync(j => j.TenantId == tenantId, ct);

        return job is null
            ? null
            : new ProvisioningJobDto(job.TenantId, job.State, job.CurrentStep, job.ErrorMessage, job.StartedAtUtc, job.CompletedAtUtc);
    }
}
