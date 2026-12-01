using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using Microsoft.Data.SqlClient;
using QuickSql.Core.Models;
using QuickSql.Core.Security;

namespace QuickSql.Core.Sql;

/// <summary>
/// Executes read-only T-SQL queries asynchronously with safety limits and timeouts.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SqlExecutionService
{
    private static readonly HashSet<string> NumericTypeNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "tinyint", "smallint", "int", "bigint", "decimal", "numeric",
        "money", "smallmoney", "float", "real", "bit"
    };

    public async Task<QueryResultTable> ExecuteReadOnlyAsync(
        ConnectionProfile profile,
        string sql,
        int maxRows,
        int connectTimeoutSeconds,
        int commandTimeoutSeconds,
        CancellationToken cancellationToken = default,
        string? databaseOverride = null)
    {
        var validation = SqlReadOnlyValidator.Validate(sql);
        if (!validation.IsValid)
        {
            throw new InvalidOperationException(validation.ErrorMessage ?? "Consulta bloqueada.");
        }

        string connectionString = ConnectionStringHelper.Build(profile, connectTimeoutSeconds, databaseOverride);
        int effectiveMaxRows = Math.Clamp(maxRows, 1, 5000);
        bool useRowCount = !validation.HasExplicitLimit;

        var sw = Stopwatch.StartNew();

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        // Apply session-level ROWCOUNT limit when the query has no TOP/OFFSET clause
        string effectiveSql = useRowCount
            ? $"SET ROWCOUNT {effectiveMaxRows};\n{sql}\n;SET ROWCOUNT 0;"
            : sql;

        await using var command = new SqlCommand(effectiveSql, connection)
        {
            CommandType = CommandType.Text,
            CommandTimeout = Math.Clamp(commandTimeoutSeconds, 1, 120)
        };

        await using var reader = await command.ExecuteReaderAsync(
            CommandBehavior.SequentialAccess,
            cancellationToken).ConfigureAwait(false);

        var columns = new List<ResultColumn>(reader.FieldCount);
        for (int i = 0; i < reader.FieldCount; i++)
        {
            string colName = reader.GetName(i);
            if (string.IsNullOrEmpty(colName))
            {
                colName = $"(col_{i + 1})";
            }

            string dataType = reader.GetDataTypeName(i);
            columns.Add(new ResultColumn(colName, dataType, NumericTypeNames.Contains(dataType)));
        }

        var rows = new List<string?[]>(Math.Min(effectiveMaxRows, 256));
        bool truncated = false;

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (rows.Count >= effectiveMaxRows)
            {
                truncated = true;
                command.Cancel();
                break;
            }

            var values = new string?[reader.FieldCount];
            for (int i = 0; i < reader.FieldCount; i++)
            {
                if (await reader.IsDBNullAsync(i, cancellationToken).ConfigureAwait(false))
                {
                    values[i] = null;
                }
                else
                {
                    values[i] = FormatCellValue(reader.GetValue(i));
                }
            }
            rows.Add(values);
        }

        sw.Stop();

        return new QueryResultTable
        {
            Columns = columns,
            Rows = rows,
            ExecutedAt = DateTimeOffset.Now,
            ElapsedMs = sw.ElapsedMilliseconds,
            Truncated = truncated,
            FromCache = false
        };
    }

    public async Task<List<string>> ListDatabasesAsync(
        ConnectionProfile profile,
        int connectTimeoutSeconds = 5,
        CancellationToken cancellationToken = default)
    {
        string connectionString = ConnectionStringHelper.Build(profile, connectTimeoutSeconds);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT name
            FROM sys.databases WITH (NOLOCK)
            WHERE state_desc = 'ONLINE'
            ORDER BY name;
            """;

        await using var cmd = new SqlCommand(sql, connection) { CommandTimeout = 6 };
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        var databases = new List<string>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            databases.Add(reader.GetString(0));
        }
        return databases;
    }

    public async Task TestConnectionAsync(
        ConnectionProfile profile,
        int connectTimeoutSeconds = 5,
        CancellationToken cancellationToken = default)
    {
        string connectionString = ConnectionStringHelper.Build(profile, connectTimeoutSeconds);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = new SqlCommand("SELECT 1", connection) { CommandTimeout = 5 };
        await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static string FormatCellValue(object value) => value switch
    {
        DateTime dt => dt.TimeOfDay == TimeSpan.Zero
            ? dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : dt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        DateTimeOffset dto => dto.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture),
        byte[] bytes => bytes.Length <= 64
            ? "0x" + Convert.ToHexString(bytes)
            : $"0x{Convert.ToHexString(bytes.AsSpan(0, 32))}... ({bytes.Length} B)",
        bool b => b ? "1" : "0",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty
    };
}
