using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SaasStarter.Data;
using SaasStarter.Models;

namespace SaasStarter.Services;

public record AppSettings(
    string CompanyName,
    string? LogoUrl,
    string DefaultRole,
    int PasswordMinLength,
    bool PasswordRequireUppercase,
    bool PasswordRequireLowercase,
    bool PasswordRequireDigit,
    bool PasswordRequireSymbol);

public interface ISettingsService
{
    Task<AppSettings> GetAsync();
    Task SaveAsync(AppSettings settings);
}

public class SettingsService : ISettingsService
{
    private const string CacheKey = "app-settings";
    public const int MinimumPasswordLength = 8;
    public static readonly string[] AllowedDefaultRoles = { Roles.Member, Roles.Manager };

    private readonly ApplicationDbContext _db;
    private readonly IMemoryCache _cache;

    public SettingsService(ApplicationDbContext db, IMemoryCache cache)
    {
        _db = db;
        _cache = cache;
    }

    public async Task<AppSettings> GetAsync()
    {
        if (_cache.TryGetValue(CacheKey, out AppSettings? cached) && cached != null)
            return cached;

        var values = await _db.SystemSettings.AsNoTracking().ToDictionaryAsync(s => s.Key, s => s.Value);
        string Get(string key, string fallback) =>
            values.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v! : fallback;
        bool GetBool(string key) => bool.TryParse(Get(key, "true"), out var b) ? b : true;

        var defaultRole = Get(SettingKeys.DefaultRole, Roles.Member);
        if (!AllowedDefaultRoles.Contains(defaultRole)) defaultRole = Roles.Member;

        var minLength = int.TryParse(Get(SettingKeys.PasswordMinLength, "8"), out var len) ? len : 8;

        var settings = new AppSettings(
            Get(SettingKeys.CompanyName, "SaasStarter"),
            values.GetValueOrDefault(SettingKeys.LogoUrl),
            defaultRole,
            Math.Max(MinimumPasswordLength, minLength),
            GetBool(SettingKeys.PasswordRequireUppercase),
            GetBool(SettingKeys.PasswordRequireLowercase),
            GetBool(SettingKeys.PasswordRequireDigit),
            GetBool(SettingKeys.PasswordRequireSymbol));

        _cache.Set(CacheKey, settings, TimeSpan.FromMinutes(10));
        return settings;
    }

    public async Task SaveAsync(AppSettings s)
    {
        var values = new Dictionary<string, string?>
        {
            [SettingKeys.CompanyName] = s.CompanyName,
            [SettingKeys.LogoUrl] = s.LogoUrl,
            [SettingKeys.DefaultRole] = s.DefaultRole,
            [SettingKeys.PasswordMinLength] = s.PasswordMinLength.ToString(),
            [SettingKeys.PasswordRequireUppercase] = s.PasswordRequireUppercase.ToString().ToLowerInvariant(),
            [SettingKeys.PasswordRequireLowercase] = s.PasswordRequireLowercase.ToString().ToLowerInvariant(),
            [SettingKeys.PasswordRequireDigit] = s.PasswordRequireDigit.ToString().ToLowerInvariant(),
            [SettingKeys.PasswordRequireSymbol] = s.PasswordRequireSymbol.ToString().ToLowerInvariant(),
        };

        var rows = await _db.SystemSettings.ToListAsync();
        foreach (var (key, value) in values)
        {
            var row = rows.FirstOrDefault(r => r.Key == key);
            if (row == null) _db.SystemSettings.Add(new SystemSetting { Key = key, Value = value });
            else row.Value = value;
        }
        await _db.SaveChangesAsync();
        _cache.Remove(CacheKey);
    }
}
