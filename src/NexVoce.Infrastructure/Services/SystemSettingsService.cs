using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NexVoce.Domain.Contracts;
using NexVoce.Domain.Entities;
using NexVoce.Domain.Enums;
using NexVoce.Infrastructure.Data;
using NexVoce.Infrastructure.Security;

namespace NexVoce.Infrastructure.Services;

public interface ISystemSettingsService
{
    Task<bool> IsInitializedAsync(CancellationToken ct = default);
    Task MarkInitializedAsync(CancellationToken ct = default);
    Task<AiProviderConfig> GetAiConfigAsync(CancellationToken ct = default);
    Task SaveAiConfigAsync(AiProviderConfig config, CancellationToken ct = default);
    Task<StorageConfig> GetStorageConfigAsync(CancellationToken ct = default);
    Task SaveStorageConfigAsync(StorageConfig config, CancellationToken ct = default);
    Task<AppPreferences> GetAppPreferencesAsync(CancellationToken ct = default);
    Task SaveAppPreferencesAsync(AppPreferences prefs, CancellationToken ct = default);
    Task<EmailSettings> GetEmailSettingsAsync(CancellationToken ct = default);
    Task SaveEmailSettingsAsync(EmailSettings settings, CancellationToken ct = default);
    Task<string?> GetSettingAsync(string key, CancellationToken ct = default);
    Task SetSettingAsync(string key, string value, bool encrypt = false, CancellationToken ct = default);
    void EnsureStorageDirectories(StorageConfig config);
}

public class SystemSettingsService(
    IDbContextFactory<NexVoceDbContext> dbFactory,
    ISecretProtector protector) : ISystemSettingsService
{
    public const string KeyInitialized = "System:Initialized";

    public async Task<bool> IsInitializedAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var setting = await db.SystemSettings.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Key == KeyInitialized, ct);
        if (setting?.Value == "true")
            return true;

        return await db.Users.AsNoTracking().AnyAsync(u => u.Role == UserRole.Admin, ct);
    }

    public async Task MarkInitializedAsync(CancellationToken ct = default)
    {
        await SetSettingAsync(KeyInitialized, "true", false, ct);
    }

    public async Task<AiProviderConfig> GetAiConfigAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var all = await db.SystemSettings.AsNoTracking()
            .Where(s => s.Key.StartsWith("Ai:"))
            .ToDictionaryAsync(s => s.Key, s => s, ct);

        string Read(string key, string fallback = "")
        {
            if (!all.TryGetValue(key, out var item)) return fallback;
            return item.IsEncrypted ? protector.Unprotect(item.Value) : item.Value;
        }

        int ReadInt(string key, int fallback) =>
            int.TryParse(Read(key), out var v) ? v : fallback;

        double ReadDouble(string key, double fallback) =>
            double.TryParse(Read(key), CultureInfo.InvariantCulture, out var v) ? v : fallback;

        var providerStr = Read("Ai:ProviderType", nameof(AiProviderType.GoogleAi));
        Enum.TryParse<AiProviderType>(providerStr, out var providerType);

        return new AiProviderConfig
        {
            ProviderType = providerType,
            GoogleApiKey = Read("Ai:GoogleApiKey"),
            GoogleModel = Read("Ai:GoogleModel", "gemini-2.5-flash"),
            GoogleMaxConcurrency = ReadInt("Ai:GoogleMaxConcurrency", 3),
            StrataEndpoint = Read("Ai:StrataEndpoint", "http://localhost:8080/v1"),
            StrataApiKey = Read("Ai:StrataApiKey"),
            StrataModel = Read("Ai:StrataModel"),
            StrataMaxConcurrency = ReadInt("Ai:StrataMaxConcurrency", 1),
            CustomExtractionPrompt = Read("Ai:CustomExtractionPrompt", AiProviderConfig.DefaultExtractionPrompt),
            VideoFps = ReadDouble("Ai:VideoFps", 1.0),
            VideoSceneThreshold = ReadDouble("Ai:VideoSceneThreshold", 0.25),
            VideoMaxFrames = ReadInt("Ai:VideoMaxFrames", 60)
        };
    }

    public async Task SaveAiConfigAsync(AiProviderConfig config, CancellationToken ct = default)
    {
        await SetSettingAsync("Ai:ProviderType", config.ProviderType.ToString(), false, ct);
        await SetSettingAsync("Ai:GoogleApiKey", config.GoogleApiKey, true, ct);
        await SetSettingAsync("Ai:GoogleModel", config.GoogleModel, false, ct);
        await SetSettingAsync("Ai:GoogleMaxConcurrency", config.GoogleMaxConcurrency.ToString(CultureInfo.InvariantCulture), false, ct);
        await SetSettingAsync("Ai:StrataEndpoint", config.StrataEndpoint, false, ct);
        await SetSettingAsync("Ai:StrataApiKey", config.StrataApiKey, true, ct);
        await SetSettingAsync("Ai:StrataModel", config.StrataModel, false, ct);
        await SetSettingAsync("Ai:StrataMaxConcurrency", config.StrataMaxConcurrency.ToString(CultureInfo.InvariantCulture), false, ct);
        await SetSettingAsync("Ai:CustomExtractionPrompt", config.CustomExtractionPrompt, false, ct);
        await SetSettingAsync("Ai:VideoFps", config.VideoFps.ToString(CultureInfo.InvariantCulture), false, ct);
        await SetSettingAsync("Ai:VideoSceneThreshold", config.VideoSceneThreshold.ToString(CultureInfo.InvariantCulture), false, ct);
        await SetSettingAsync("Ai:VideoMaxFrames", config.VideoMaxFrames.ToString(CultureInfo.InvariantCulture), false, ct);
    }

    public async Task<StorageConfig> GetStorageConfigAsync(CancellationToken ct = default)
    {
        return new StorageConfig
        {
            UploadsPath = await GetSettingAsync("Storage:UploadsPath", ct) ?? "data/uploads",
            ProcessingPath = await GetSettingAsync("Storage:ProcessingPath", ct) ?? "data/processing",
            ExportsPath = await GetSettingAsync("Storage:ExportsPath", ct) ?? "data/exports"
        };
    }

    public async Task SaveStorageConfigAsync(StorageConfig config, CancellationToken ct = default)
    {
        await SetSettingAsync("Storage:UploadsPath", config.UploadsPath, false, ct);
        await SetSettingAsync("Storage:ProcessingPath", config.ProcessingPath, false, ct);
        await SetSettingAsync("Storage:ExportsPath", config.ExportsPath, false, ct);
        EnsureStorageDirectories(config);
    }

    public async Task<AppPreferences> GetAppPreferencesAsync(CancellationToken ct = default)
    {
        var lang = await GetSettingAsync("App:DefaultLanguage", ct) ?? "it";
        var dark = await GetSettingAsync("App:DefaultDarkMode", ct) == "true";
        return new AppPreferences { DefaultLanguage = lang, DefaultDarkMode = dark };
    }

    public async Task SaveAppPreferencesAsync(AppPreferences prefs, CancellationToken ct = default)
    {
        await SetSettingAsync("App:DefaultLanguage", prefs.DefaultLanguage, false, ct);
        await SetSettingAsync("App:DefaultDarkMode", prefs.DefaultDarkMode ? "true" : "false", false, ct);
    }

    public async Task<EmailSettings> GetEmailSettingsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var all = await db.SystemSettings.AsNoTracking()
            .Where(s => s.Key.StartsWith("Email:"))
            .ToDictionaryAsync(s => s.Key, s => s, ct);

        string Read(string key, string fallback = "")
        {
            if (!all.TryGetValue(key, out var item)) return fallback;
            return item.IsEncrypted ? protector.Unprotect(item.Value) : item.Value;
        }

        var secStr = Read("Email:SecurityMode", nameof(SmtpSecurityMode.StartTls));
        Enum.TryParse<SmtpSecurityMode>(secStr, true, out var secMode);

        return new EmailSettings
        {
            Enabled = Read("Email:Enabled") == "true",
            SmtpHost = Read("Email:SmtpHost"),
            SmtpPort = int.TryParse(Read("Email:SmtpPort"), out var port) ? port : 587,
            SecurityMode = secMode,
            SmtpUsername = Read("Email:SmtpUsername"),
            SmtpPassword = Read("Email:SmtpPassword"),
            FromEmail = Read("Email:FromEmail"),
            FromName = Read("Email:FromName", "NexVoce"),
            DefaultCc = Read("Email:DefaultCc"),
            SubjectTemplate = Read("Email:SubjectTemplate", EmailSettings.DefaultSubjectTemplate),
            BodyTemplate = Read("Email:BodyTemplate", EmailSettings.DefaultBodyTemplate)
        };
    }

    public async Task SaveEmailSettingsAsync(EmailSettings settings, CancellationToken ct = default)
    {
        await SetSettingAsync("Email:Enabled", settings.Enabled ? "true" : "false", false, ct);
        await SetSettingAsync("Email:SmtpHost", settings.SmtpHost?.Trim() ?? string.Empty, false, ct);
        await SetSettingAsync("Email:SmtpPort", settings.SmtpPort.ToString(CultureInfo.InvariantCulture), false, ct);
        await SetSettingAsync("Email:SecurityMode", settings.SecurityMode.ToString(), false, ct);
        await SetSettingAsync("Email:SmtpUsername", settings.SmtpUsername?.Trim() ?? string.Empty, false, ct);
        await SetSettingAsync("Email:SmtpPassword", settings.SmtpPassword ?? string.Empty, true, ct);
        await SetSettingAsync("Email:FromEmail", settings.FromEmail?.Trim() ?? string.Empty, false, ct);
        await SetSettingAsync("Email:FromName", settings.FromName?.Trim() ?? string.Empty, false, ct);
        await SetSettingAsync("Email:DefaultCc", settings.DefaultCc?.Trim() ?? string.Empty, false, ct);
        await SetSettingAsync("Email:SubjectTemplate", settings.SubjectTemplate ?? EmailSettings.DefaultSubjectTemplate, false, ct);
        await SetSettingAsync("Email:BodyTemplate", settings.BodyTemplate ?? EmailSettings.DefaultBodyTemplate, false, ct);
    }

    public async Task<string?> GetSettingAsync(string key, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var item = await db.SystemSettings.AsNoTracking().FirstOrDefaultAsync(x => x.Key == key, ct);
        if (item is null) return null;
        return item.IsEncrypted ? protector.Unprotect(item.Value) : item.Value;
    }

    public async Task SetSettingAsync(string key, string value, bool encrypt = false, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var storedValue = encrypt ? protector.Protect(value) : value;
        var existing = await db.SystemSettings.FirstOrDefaultAsync(x => x.Key == key, ct);
        if (existing is null)
        {
            db.SystemSettings.Add(new SystemSetting
            {
                Key = key,
                Value = storedValue,
                IsEncrypted = encrypt,
                UpdatedAtUtc = DateTime.UtcNow
            });
        }
        else
        {
            existing.Value = storedValue;
            existing.IsEncrypted = encrypt;
            existing.UpdatedAtUtc = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct);
    }

    public void EnsureStorageDirectories(StorageConfig config)
    {
        Directory.CreateDirectory(config.UploadsPath);
        Directory.CreateDirectory(config.ProcessingPath);
        Directory.CreateDirectory(config.ExportsPath);
    }
}
