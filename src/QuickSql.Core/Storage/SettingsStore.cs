using System.Text.Json;
using QuickSql.Core.Models;
using QuickSql.Core.Security;

namespace QuickSql.Core.Storage;

/// <summary>
/// Loads and atomically saves <see cref="AppSettings"/> as JSON.
/// Sensitive fields inside <see cref="ConnectionProfile"/> are encrypted via DPAPI before saving.
/// </summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _settingsPath;

    public SettingsStore(string? settingsPath = null)
    {
        _settingsPath = settingsPath ?? AppPaths.SettingsFilePath;
    }

    public AppSettings Load()
    {
        if (!File.Exists(_settingsPath))
        {
            TryMigrateLegacySettings();
        }

        if (!File.Exists(_settingsPath))
        {
            return new AppSettings();
        }

        try
        {
            string json = File.ReadAllText(_settingsPath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (settings is null)
            {
                return new AppSettings();
            }

            if (MigratePlaintextSecrets(settings))
            {
                Save(settings);
            }

            return settings;
        }
        catch
        {
            return new AppSettings();
        }
    }

    private static bool MigratePlaintextSecrets(AppSettings settings)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        bool migrated = false;
        foreach (var profile in settings.Connections)
        {
            if (!string.IsNullOrEmpty(profile.EncryptedPassword) &&
                !DpapiSecretProtector.IsProtected(profile.EncryptedPassword))
            {
                profile.EncryptedPassword = DpapiSecretProtector.Protect(profile.EncryptedPassword);
                migrated = true;
            }

            if (!string.IsNullOrEmpty(profile.EncryptedCustomConnectionString) &&
                !DpapiSecretProtector.IsProtected(profile.EncryptedCustomConnectionString))
            {
                profile.EncryptedCustomConnectionString = DpapiSecretProtector.Protect(profile.EncryptedCustomConnectionString);
                migrated = true;
            }
        }

        return migrated;
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        string? dir = Path.GetDirectoryName(_settingsPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string tempPath = _settingsPath + ".tmp";
        string json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, _settingsPath, overwrite: true);
    }

    private void TryMigrateLegacySettings()
    {
        try
        {
            if (!_settingsPath.Equals(AppPaths.SettingsFilePath, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            string legacyPath = Path.Combine(AppPaths.LegacyRootDirectory, "config.json");
            if (!File.Exists(legacyPath))
            {
                return;
            }

            string? dir = Path.GetDirectoryName(_settingsPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.Copy(legacyPath, _settingsPath, overwrite: false);
        }
        catch
        {
            // Ignore migration errors; user can reconfigure cleanly
        }
    }
}
