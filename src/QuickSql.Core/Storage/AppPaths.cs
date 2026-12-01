namespace QuickSql.Core.Storage;

/// <summary>
/// Centralizes local application data paths for settings, result caches, and schema caches.
/// </summary>
public static class AppPaths
{
    public static string RootDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SQuickL");

    public static string LegacyRootDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuickSql");

    public static string SettingsFilePath => Path.Combine(RootDirectory, "config.json");
    public static string QueryCacheDirectory => Path.Combine(RootDirectory, "cache");
    public static string SchemaCacheDirectory => Path.Combine(RootDirectory, "schema");
}
