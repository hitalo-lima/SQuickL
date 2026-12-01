using System.Runtime.Versioning;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using QuickSql.Core.Models;
using QuickSql.Core.Storage;

namespace QuickSql.Core.Sql;

/// <summary>
/// Loads and caches lightweight table/view and column names from SQL Server INFORMATION_SCHEMA
/// in the background so syntax coloring and simple Intellisense stay snappy.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SchemaMetadataService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _schemaDir;

    public SchemaMetadataService(string? schemaDir = null)
    {
        _schemaDir = schemaDir ?? AppPaths.SchemaCacheDirectory;
    }

    public async Task<SchemaMetadataCache?> LoadCachedAsync(
        string connectionId,
        string? databaseName = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(connectionId)) return null;
        string path = GetCachePath(connectionId, databaseName);
        if (!File.Exists(path)) return null;

        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync<SchemaMetadataCache>(stream, JsonOptions, ct)
                .ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }

    public async Task<SchemaMetadataCache> RefreshFromServerAsync(
        ConnectionProfile profile,
        int connectTimeoutSeconds = 5,
        CancellationToken ct = default,
        string? databaseOverride = null)
    {
        string effectiveDb = string.IsNullOrWhiteSpace(databaseOverride) ? profile.Database : databaseOverride.Trim();
        string connectionString = ConnectionStringHelper.Build(profile, connectTimeoutSeconds, effectiveDb);

        var tablesByKey = new Dictionary<string, TableSchemaInfo>(StringComparer.OrdinalIgnoreCase);

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct).ConfigureAwait(false);

        const string tablesSql = """
            SELECT TABLE_SCHEMA, TABLE_NAME, TABLE_TYPE
            FROM INFORMATION_SCHEMA.TABLES WITH (NOLOCK)
            ORDER BY TABLE_SCHEMA, TABLE_NAME;
            """;

        await using (var cmd = new SqlCommand(tablesSql, connection) { CommandTimeout = 8 })
        await using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                string schema = reader.GetString(0);
                string name = reader.GetString(1);
                string type = reader.GetString(2);
                string key = $"{schema}.{name}";
                tablesByKey[key] = new TableSchemaInfo
                {
                    Schema = schema,
                    Name = name,
                    TableType = type
                };
            }
        }

        const string colsSql = """
            SELECT TABLE_SCHEMA, TABLE_NAME, COLUMN_NAME, DATA_TYPE
            FROM INFORMATION_SCHEMA.COLUMNS WITH (NOLOCK)
            ORDER BY TABLE_SCHEMA, TABLE_NAME, ORDINAL_POSITION;
            """;

        await using (var cmd = new SqlCommand(colsSql, connection) { CommandTimeout = 10 })
        await using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                string schema = reader.GetString(0);
                string table = reader.GetString(1);
                string col = reader.GetString(2);
                string dataType = reader.GetString(3);
                string key = $"{schema}.{table}";

                if (tablesByKey.TryGetValue(key, out var tableInfo))
                {
                    tableInfo.Columns.Add(new ColumnSchemaInfo
                    {
                        Name = col,
                        DataType = dataType
                    });
                }
            }
        }

        var cache = new SchemaMetadataCache
        {
            ConnectionId = profile.Id,
            UpdatedAt = DateTimeOffset.Now,
            Tables = [.. tablesByKey.Values]
        };

        Directory.CreateDirectory(_schemaDir);
        string path = GetCachePath(profile.Id, effectiveDb);
        string tempPath = path + ".tmp";
        await using (var stream = File.Create(tempPath))
        {
            await JsonSerializer.SerializeAsync(stream, cache, JsonOptions, ct).ConfigureAwait(false);
        }
        File.Move(tempPath, path, overwrite: true);

        return cache;
    }

    private string GetCachePath(string connectionId, string? databaseName)
    {
        string safeId = string.Concat(connectionId.Select(c => char.IsLetterOrDigit(c) ? c : '_'));
        string safeDb = string.IsNullOrWhiteSpace(databaseName)
            ? "default"
            : string.Concat(databaseName.Select(c => char.IsLetterOrDigit(c) ? c : '_'));
        return Path.Combine(_schemaDir, $"{safeId}_{safeDb}.json");
    }
}
