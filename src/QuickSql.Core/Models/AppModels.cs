using System.Text.Json.Serialization;

namespace QuickSql.Core.Models;

/// <summary>
/// Authentication mode supported for SQL Server connections.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AuthMode
{
    WindowsIntegrated,
    SqlAuthentication
}

/// <summary>
/// Represents a SQL Server connection profile stored with DPAPI-encrypted secrets.
/// </summary>
public sealed class ConnectionProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string Server { get; set; } = string.Empty;
    public string Database { get; set; } = string.Empty;
    public AuthMode AuthMode { get; set; } = AuthMode.WindowsIntegrated;
    public string Username { get; set; } = string.Empty;

    /// <summary>
    /// DPAPI-encrypted SQL password (when using SQL Authentication).
    /// </summary>
    public string? EncryptedPassword { get; set; }

    /// <summary>
    /// Optional DPAPI-encrypted raw connection string override.
    /// </summary>
    public string? EncryptedCustomConnectionString { get; set; }

    public bool TrustServerCertificate { get; set; } = true;
    public bool Encrypt { get; set; } = false;
    public bool ReadOnlyApplicationIntent { get; set; } = false;

    public override string ToString() => string.IsNullOrWhiteSpace(Name) ? $"{Server}/{Database}" : Name;
}

/// <summary>
/// Named saved SQL query for quick switching and cached preview.
/// </summary>
public sealed class SavedQuery
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string ConnectionId { get; set; } = string.Empty;
    public string? Database { get; set; }
    public string Sql { get; set; } = string.Empty;
    public int? MaxRowsOverride { get; set; }
    public DateTimeOffset? LastExecutedAt { get; set; }

    public override string ToString() => Name;
}

/// <summary>
/// Global hotkey configuration (Win32 RegisterHotKey modifiers + virtual key).
/// Default is Ctrl + Shift + Q.
/// </summary>
public sealed class HotkeySetting
{
    /// <summary>
    /// Win32 modifier bitmask: Alt=1, Control=2, Shift=4, Win=8.
    /// </summary>
    public uint Modifiers { get; set; } = 2 | 4;

    /// <summary>
    /// Win32 virtual key code (default 0x51 = 'Q').
    /// </summary>
    public uint VirtualKey { get; set; } = 0x51;

    public string FormatDisplay()
    {
        var parts = new List<string>(4);
        if ((Modifiers & 2) != 0) parts.Add("Ctrl");
        if ((Modifiers & 4) != 0) parts.Add("Shift");
        if ((Modifiers & 1) != 0) parts.Add("Alt");
        if ((Modifiers & 8) != 0) parts.Add("Win");
        parts.Add(FormatVirtualKey(VirtualKey));
        return string.Join(" + ", parts);
    }

    private static string FormatVirtualKey(uint vk) => vk switch
    {
        >= 0x41 and <= 0x5A => ((char)vk).ToString(),
        >= 0x30 and <= 0x39 => ((char)vk).ToString(),
        >= 0x70 and <= 0x87 => $"F{vk - 0x6F}",
        0x20 => "Space",
        0xC0 => "`",
        _ => $"0x{vk:X2}"
    };
}

/// <summary>
/// Persistent application settings stored in JSON.
/// </summary>
public sealed class AppSettings
{
    public List<ConnectionProfile> Connections { get; set; } = [];
    public List<SavedQuery> SavedQueries { get; set; } = [];
    public string? ActiveConnectionId { get; set; }
    public string? ActiveQueryId { get; set; }
    public string LastAdHocSql { get; set; } = string.Empty;
    public HotkeySetting Hotkey { get; set; } = new();
    public int DefaultMaxRows { get; set; } = 50;
    public int ConnectionTimeoutSeconds { get; set; } = 5;
    public int CommandTimeoutSeconds { get; set; } = 15;
    public bool StartMinimizedToTray { get; set; } = true;
    public int WindowWidth { get; set; } = 1020;
    public int WindowHeight { get; set; } = 660;
    public int SplitterDistance { get; set; } = 230;
}

/// <summary>
/// Describes a column in a query result grid.
/// </summary>
public sealed record ResultColumn(string Name, string TypeName, bool IsNumeric);

/// <summary>
/// Lightweight in-memory tabular result optimized for fast filtering and virtual grid rendering.
/// </summary>
public sealed class QueryResultTable
{
    public IReadOnlyList<ResultColumn> Columns { get; init; } = [];
    public IReadOnlyList<string?[]> Rows { get; init; } = [];
    public DateTimeOffset ExecutedAt { get; init; }
    public long ElapsedMs { get; init; }
    public bool Truncated { get; init; }
    public bool FromCache { get; init; }
}

/// <summary>
/// Serialized JSON cache payload for a query's last result.
/// </summary>
public sealed class CachedQueryResult
{
    public string QueryKey { get; set; } = string.Empty;
    public string ConnectionId { get; set; } = string.Empty;
    public string Sql { get; set; } = string.Empty;
    public DateTimeOffset ExecutedAt { get; set; }
    public long ElapsedMs { get; set; }
    public bool Truncated { get; set; }
    public List<ResultColumn> Columns { get; set; } = [];
    public List<string?[]> Rows { get; set; } = [];

    public QueryResultTable ToResultTable(bool fromCache = true) => new()
    {
        Columns = Columns,
        Rows = Rows,
        ExecutedAt = ExecutedAt,
        ElapsedMs = ElapsedMs,
        Truncated = Truncated,
        FromCache = fromCache
    };
}

/// <summary>
/// Lightweight column metadata for simple SQL Intellisense.
/// </summary>
public sealed class ColumnSchemaInfo
{
    public string Name { get; set; } = string.Empty;
    public string DataType { get; set; } = string.Empty;
}

/// <summary>
/// Lightweight table/view metadata for DBeaver-style highlighting and simple Intellisense.
/// </summary>
public sealed class TableSchemaInfo
{
    public string Schema { get; set; } = "dbo";
    public string Name { get; set; } = string.Empty;
    public string TableType { get; set; } = "BASE TABLE";
    public List<ColumnSchemaInfo> Columns { get; set; } = [];

    [JsonIgnore]
    public string FullName => string.Equals(Schema, "dbo", StringComparison.OrdinalIgnoreCase)
        ? Name
        : $"{Schema}.{Name}";
}

/// <summary>
/// Per-connection cached schema metadata.
/// </summary>
public sealed class SchemaMetadataCache
{
    public string ConnectionId { get; set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; set; }
    public List<TableSchemaInfo> Tables { get; set; } = [];
}
