using QuickSql.Core.Models;

namespace QuickSql.Core.Filtering;

/// <summary>
/// Performs fast in-memory filtering across all columns of a <see cref="QueryResultTable"/>.
/// Supports space-separated AND terms (all terms must match somewhere in the row).
/// </summary>
public static class ResultFilter
{
    public static List<int> FilterRowIndices(QueryResultTable? table, string? searchText)
    {
        if (table is null || table.Rows.Count == 0)
        {
            return [];
        }

        if (string.IsNullOrWhiteSpace(searchText))
        {
            var all = new List<int>(table.Rows.Count);
            for (int i = 0; i < table.Rows.Count; i++) all.Add(i);
            return all;
        }

        string[] terms = searchText.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (terms.Length == 0)
        {
            var all = new List<int>(table.Rows.Count);
            for (int i = 0; i < table.Rows.Count; i++) all.Add(i);
            return all;
        }

        var matches = new List<int>(Math.Min(table.Rows.Count, 128));

        for (int rowIndex = 0; rowIndex < table.Rows.Count; rowIndex++)
        {
            var row = table.Rows[rowIndex];
            bool allTermsMatched = true;

            for (int t = 0; t < terms.Length; t++)
            {
                string term = terms[t];
                bool termFoundInRow = false;

                for (int col = 0; col < row.Length; col++)
                {
                    string? cell = row[col];
                    if (cell is not null && cell.Contains(term, StringComparison.OrdinalIgnoreCase))
                    {
                        termFoundInRow = true;
                        break;
                    }
                }

                if (!termFoundInRow)
                {
                    allTermsMatched = false;
                    break;
                }
            }

            if (allTermsMatched)
            {
                matches.Add(rowIndex);
            }
        }

        return matches;
    }
}
