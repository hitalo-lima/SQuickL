using System.Text;
using QuickSql.Core.Models;

namespace QuickSql.Core.Formatting;

/// <summary>
/// Formats grid rows as TSV or RFC-4180 CSV for quick clipboard copy.
/// </summary>
public static class ClipboardFormatter
{
    public static string FormatRowAsTsv(
        IReadOnlyList<ResultColumn> columns,
        string?[] row,
        bool includeHeader = false)
        => FormatRowsAsTsv(columns, [row], includeHeader);

    public static string FormatRowsAsTsv(
        IReadOnlyList<ResultColumn> columns,
        IEnumerable<string?[]> rows,
        bool includeHeader = false)
    {
        var sb = new StringBuilder();
        if (includeHeader && columns.Count > 0)
        {
            sb.AppendJoin('\t', columns.Select(c => SanitizeTsv(c.Name)));
            sb.AppendLine();
        }

        bool first = true;
        foreach (var row in rows)
        {
            if (!first) sb.AppendLine();
            first = false;
            sb.AppendJoin('\t', row.Select(v => SanitizeTsv(v ?? string.Empty)));
        }

        return sb.ToString();
    }

    public static string FormatRowAsCsv(
        IReadOnlyList<ResultColumn> columns,
        string?[] row,
        bool includeHeader = true)
        => FormatRowsAsCsv(columns, [row], includeHeader);

    public static string FormatRowsAsCsv(
        IReadOnlyList<ResultColumn> columns,
        IEnumerable<string?[]> rows,
        bool includeHeader = true)
    {
        var sb = new StringBuilder();
        if (includeHeader && columns.Count > 0)
        {
            sb.AppendJoin(',', columns.Select(c => EscapeCsv(c.Name)));
            sb.AppendLine();
        }

        bool first = true;
        foreach (var row in rows)
        {
            if (!first) sb.AppendLine();
            first = false;
            sb.AppendJoin(',', row.Select(v => EscapeCsv(v ?? string.Empty)));
        }

        return sb.ToString();
    }

    private static string SanitizeTsv(string value)
        => value.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ');

    private static string EscapeCsv(string value)
    {
        if (value.Contains('"') || value.Contains(',') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }
        return value;
    }
}
