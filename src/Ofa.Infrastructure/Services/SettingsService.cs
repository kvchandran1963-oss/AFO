using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Application.Settings;
using Ofa.Domain.Entities.Master;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Services;

public sealed class SettingsService : ISettingsService
{
    private readonly TenantDbContext _tenantDb;
    private readonly MasterDbContext _masterDb;
    private readonly ITenantContext _tenantContext;

    public SettingsService(TenantDbContext tenantDb, MasterDbContext masterDb, ITenantContext tenantContext)
    {
        _tenantDb = tenantDb;
        _masterDb = masterDb;
        _tenantContext = tenantContext;
    }

    public async Task<ResolvedSettingsResponse> GetResolvedSettingsAsync(SettingScopeContext scopeContext, CancellationToken ct = default)
    {
        var rows = await _tenantDb.SettingEntries
            .AsNoTracking()
            .Where(s =>
                s.Scope == SettingScope.Company ||
                (s.Scope == SettingScope.Branch && scopeContext.BranchId != null && s.BranchId == scopeContext.BranchId) ||
                (s.Scope == SettingScope.Godown && scopeContext.GodownId != null && s.GodownId == scopeContext.GodownId) ||
                (s.Scope == SettingScope.User && scopeContext.UserId != null && s.UserId == scopeContext.UserId) ||
                (s.Scope == SettingScope.Terminal && scopeContext.TerminalId != null && s.TerminalId == scopeContext.TerminalId))
            .ToListAsync(ct);

        var byKey = rows.GroupBy(r => r.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        var (policiesByKey, enabledModules, version) = await LoadTenantPolicyAndModulesAsync(ct);

        var resolved = new List<ResolvedSettingDto>(SettingsCatalogue.All.Count);
        foreach (var def in SettingsCatalogue.All)
        {
            // Gate by active package modules if tenant modules resolved
            if (enabledModules is not null && !string.IsNullOrWhiteSpace(def.RequiredModule)
                && !enabledModules.Contains(def.RequiredModule))
            {
                continue;
            }

            // Gate by SuperAdmin per-tenant setting allowlist when policies exist for this tenant
            TenantSettingPolicy? policy = null;
            if (policiesByKey is not null)
            {
                policiesByKey.TryGetValue(def.Key, out policy);
                if (policy is not null && !policy.IsAllowed)
                    continue;
            }

            byKey.TryGetValue(def.Key, out var candidates);
            var winning = SelectMostSpecific(candidates, scopeContext);

            var rawJson = winning?.ValueJson ?? policy?.InitialValueJson ?? def.DefaultValueJson;
            var parsedValue = DeserializeTypedValue(rawJson, def.DataType);

            resolved.Add(new ResolvedSettingDto(
                def.Key,
                def.Section,
                def.Group,
                def.DataType,
                def.Icon,
                def.Label,
                def.LabelMl,
                def.Description,
                def.DescriptionMl,
                parsedValue,
                winning?.Scope,
                winning is not null || policy?.InitialValueJson is not null,
                def.LegacyPhpKey,
                def.Options,
                def.AllowedScopes,
                def.Min,
                def.Max,
                def.RequiredModule,
                def.LockAfterFirstPosting));
        }

        return new ResolvedSettingsResponse(version, resolved);
    }

    public async Task<ResolvedSettingDto> GetSettingAsync(string key, SettingScopeContext scopeContext, CancellationToken ct = default)
    {
        var all = await GetResolvedSettingsAsync(scopeContext, ct);
        return all.Settings.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"Setting key '{key}' is not defined in SettingsCatalogue.");
    }

    public async Task SaveSettingsAsync(SaveSettingsRequest request, long updatedByUserId, CancellationToken ct = default)
    {
        var (policiesByKey, enabledModules, _) = await LoadTenantPolicyAndModulesAsync(ct);

        foreach (var item in request.Items)
        {
            if (!SettingsCatalogue.ByKey.TryGetValue(item.Key, out var def))
                throw new ArgumentException($"Unknown setting key '{item.Key}'.");

            if (enabledModules is not null && !string.IsNullOrWhiteSpace(def.RequiredModule)
                && !enabledModules.Contains(def.RequiredModule))
                throw new InvalidOperationException($"Setting '{item.Key}' requires module '{def.RequiredModule}', which is not included in this tenant's package.");

            if (policiesByKey is not null && policiesByKey.TryGetValue(def.Key, out var policy) && !policy.IsAllowed)
                throw new InvalidOperationException($"Setting '{item.Key}' is disabled by SuperAdmin policy for this tenant.");

            if (!def.AllowedScopes.Contains(request.Scope))
                throw new InvalidOperationException($"Setting '{item.Key}' cannot be saved at scope '{request.Scope}'.");

            var branchId = request.Scope >= SettingScope.Branch ? request.BranchId : null;
            var godownId = request.Scope == SettingScope.Godown ? request.GodownId : null;
            var userId = request.Scope == SettingScope.User ? request.UserId : null;
            var terminalId = request.Scope == SettingScope.Terminal ? request.TerminalId : null;

            var valueJson = JsonSerializer.Serialize(item.Value);
            var existing = await _tenantDb.SettingEntries.FirstOrDefaultAsync(s =>
                s.Key == def.Key &&
                s.Scope == request.Scope &&
                s.BranchId == branchId &&
                s.GodownId == godownId &&
                s.UserId == userId &&
                s.TerminalId == terminalId, ct);

            if (existing is null)
            {
                _tenantDb.SettingEntries.Add(new SettingEntry
                {
                    Key = def.Key,
                    Scope = request.Scope,
                    BranchId = branchId,
                    GodownId = godownId,
                    UserId = userId,
                    TerminalId = terminalId,
                    ValueJson = valueJson,
                    RowVersion = 1,
                    CreatedByUserId = updatedByUserId
                });
            }
            else
            {
                existing.ValueJson = valueJson;
                existing.RowVersion += 1;
                existing.UpdatedByUserId = updatedByUserId;
            }
        }

        await _tenantDb.SaveChangesAsync(ct);

        if (!string.IsNullOrWhiteSpace(_tenantContext.TenantKey))
        {
            var tenant = await _masterDb.Tenants.FirstOrDefaultAsync(t => t.TenantKey == _tenantContext.TenantKey, ct);
            if (tenant is not null)
            {
                tenant.SettingsVersion += 1;
                await _masterDb.SaveChangesAsync(ct);
            }
        }
    }

    private async Task<(Dictionary<string, TenantSettingPolicy>? Policies, HashSet<string>? Modules, long Version)> LoadTenantPolicyAndModulesAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_tenantContext.TenantKey))
            return (null, null, 1);

        var tenant = await _masterDb.Tenants
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.TenantKey == _tenantContext.TenantKey, ct);
        if (tenant is null)
            return (null, null, 1);

        var policies = await _masterDb.TenantSettingPolicies
            .AsNoTracking()
            .Where(p => p.TenantId == tenant.Id)
            .ToListAsync(ct);

        Dictionary<string, TenantSettingPolicy>? policyMap = policies.Count > 0
            ? policies.ToDictionary(p => p.SettingKey, StringComparer.OrdinalIgnoreCase)
            : null;

        HashSet<string>? modules = null;
        var activeSub = await _masterDb.TenantSubscriptions
            .AsNoTracking()
            .Include(s => s.Package)
            .ThenInclude(p => p!.Modules)
            .ThenInclude(m => m.AppModule)
            .Where(s => s.TenantId == tenant.Id && s.IsActive)
            .OrderByDescending(s => s.Id)
            .FirstOrDefaultAsync(ct);

        if (activeSub?.Package is not null)
        {
            modules = activeSub.Package.Modules
                .Where(m => m.AppModule is not null)
                .Select(m => m.AppModule!.Key)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var overrides = await _masterDb.TenantEntitlementOverrides
                .AsNoTracking()
                .Where(o => o.TenantId == tenant.Id && o.OverrideType == "Module")
                .ToListAsync(ct);
            foreach (var ov in overrides)
            {
                if (string.Equals(ov.Value, "true", StringComparison.OrdinalIgnoreCase))
                    modules.Add(ov.Key);
                else if (string.Equals(ov.Value, "false", StringComparison.OrdinalIgnoreCase))
                    modules.Remove(ov.Key);
            }
        }

        return (policyMap, modules, tenant.SettingsVersion);
    }

    private static SettingEntry? SelectMostSpecific(List<SettingEntry>? entries, SettingScopeContext ctx)
    {
        if (entries is null || entries.Count == 0) return null;

        // Precedence: Terminal -> User -> Godown -> Branch -> Company
        return entries.FirstOrDefault(e => e.Scope == SettingScope.Terminal && ctx.TerminalId != null && e.TerminalId == ctx.TerminalId)
            ?? entries.FirstOrDefault(e => e.Scope == SettingScope.User && ctx.UserId != null && e.UserId == ctx.UserId)
            ?? entries.FirstOrDefault(e => e.Scope == SettingScope.Godown && ctx.GodownId != null && e.GodownId == ctx.GodownId)
            ?? entries.FirstOrDefault(e => e.Scope == SettingScope.Branch && ctx.BranchId != null && e.BranchId == ctx.BranchId)
            ?? entries.FirstOrDefault(e => e.Scope == SettingScope.Company);
    }

    private static object? DeserializeTypedValue(string json, SettingDataType type)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        return type switch
        {
            SettingDataType.Bool => JsonSerializer.Deserialize<bool>(json),
            SettingDataType.Int => JsonSerializer.Deserialize<int>(json),
            SettingDataType.Decimal or SettingDataType.Percent or SettingDataType.Money => JsonSerializer.Deserialize<decimal>(json),
            SettingDataType.Text or SettingDataType.Enum => JsonSerializer.Deserialize<string>(json),
            _ => JsonSerializer.Deserialize<JsonElement>(json)
        };
    }
}
