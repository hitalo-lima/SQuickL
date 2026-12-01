using QuickSql.Core.Models;

namespace QuickSql.Core.Sql;

public enum AutocompleteItemKind
{
    Keyword,
    Function,
    Table,
    Column
}

public sealed record AutocompleteItem(
    string Label,
    string InsertText,
    AutocompleteItemKind Kind,
    string Detail);

public sealed record AutocompleteResult(
    int ReplaceStart,
    int ReplaceLength,
    IReadOnlyList<AutocompleteItem> Items);

/// <summary>
/// Fast, lightweight Intellisense suggestion engine for T-SQL keywords, functions,
/// cached tables/views, and columns (including table/alias dot qualification).
/// </summary>
public static class SqlAutocompleteEngine
{
    public static AutocompleteResult Suggest(
        string sql,
        int caretIndex,
        SchemaMetadataCache? schema,
        bool forceShowAll = false,
        int maxItems = 15)
    {
        if (string.IsNullOrEmpty(sql) || caretIndex < 0)
        {
            return forceShowAll
                ? new AutocompleteResult(0, 0, BuildKeywordAndTableSuggestions("", schema, maxItems))
                : new AutocompleteResult(0, 0, []);
        }

        int pos = Math.Clamp(caretIndex, 0, sql.Length);

        // Extract current identifier token before caret
        int wordStart = pos;
        while (wordStart > 0 && IsIdentifierChar(sql[wordStart - 1]))
        {
            wordStart--;
        }

        string prefix = sql[wordStart..pos];
        bool hasDotBefore = wordStart > 0 && sql[wordStart - 1] == '.';

        if (hasDotBefore)
        {
            int qualifierEnd = wordStart - 1;
            int qualifierStart = qualifierEnd;
            while (qualifierStart > 0 && IsIdentifierChar(sql[qualifierStart - 1]))
            {
                qualifierStart--;
            }

            string qualifier = sql[qualifierStart..qualifierEnd];
            var dotSuggestions = SuggestAfterDot(sql, qualifier, prefix, schema, maxItems);
            return new AutocompleteResult(wordStart, pos - wordStart, dotSuggestions);
        }

        if (!forceShowAll && prefix.Length < 1)
        {
            return new AutocompleteResult(pos, 0, []);
        }

        // Check if caret immediately follows FROM or JOIN to prioritize tables
        bool afterFromOrJoin = IsImmediatelyAfterFromOrJoin(sql, wordStart);
        var items = BuildGeneralSuggestions(sql, prefix, schema, afterFromOrJoin, maxItems);
        return new AutocompleteResult(wordStart, pos - wordStart, items);
    }

    private static IReadOnlyList<AutocompleteItem> SuggestAfterDot(
        string sql,
        string qualifier,
        string prefix,
        SchemaMetadataCache? schema,
        int maxItems)
    {
        if (schema is null || schema.Tables.Count == 0 || string.IsNullOrWhiteSpace(qualifier))
        {
            return [];
        }

        var results = new List<AutocompleteItem>(maxItems);

        // 1. Check if qualifier is a schema name (e.g. dbo.Users)
        var schemaTables = schema.Tables
            .Where(t => t.Schema.Equals(qualifier, StringComparison.OrdinalIgnoreCase) &&
                        MatchesPrefix(t.Name, prefix))
            .OrderBy(t => !t.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .Take(maxItems);

        foreach (var table in schemaTables)
        {
            results.Add(new AutocompleteItem(table.Name, table.Name, AutocompleteItemKind.Table, table.TableType));
        }

        if (results.Count >= maxItems)
        {
            return results;
        }

        // 2. Resolve alias -> table name from FROM/JOIN clauses, or match table directly
        var aliases = ExtractTableAliases(sql);
        string targetTableName = aliases.TryGetValue(qualifier, out var mapped) ? mapped : qualifier;

        var matchingTables = schema.Tables
            .Where(t => t.Name.Equals(targetTableName, StringComparison.OrdinalIgnoreCase) ||
                        t.FullName.Equals(targetTableName, StringComparison.OrdinalIgnoreCase));

        foreach (var table in matchingTables)
        {
            foreach (var col in table.Columns)
            {
                if (!MatchesPrefix(col.Name, prefix)) continue;
                results.Add(new AutocompleteItem(
                    col.Name,
                    col.Name,
                    AutocompleteItemKind.Column,
                    $"{table.Name} ({col.DataType})"));
                if (results.Count >= maxItems) break;
            }
            if (results.Count >= maxItems) break;
        }

        return results;
    }

    private static IReadOnlyList<AutocompleteItem> BuildGeneralSuggestions(
        string sql,
        string prefix,
        SchemaMetadataCache? schema,
        bool prioritizeTables,
        int maxItems)
    {
        var candidates = new List<(AutocompleteItem Item, int Score)>();
        var referencedTables = ExtractReferencedTableNames(sql);

        if (schema is not null)
        {
            // Columns of tables already referenced in the query get high relevance
            if (!prioritizeTables && referencedTables.Count > 0)
            {
                var seenCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var table in schema.Tables)
                {
                    if (!referencedTables.Contains(table.Name) && !referencedTables.Contains(table.FullName))
                        continue;

                    foreach (var col in table.Columns)
                    {
                        if (!MatchesPrefix(col.Name, prefix) || !seenCols.Add(col.Name)) continue;
                        int score = col.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? 10 : 25;
                        candidates.Add((new AutocompleteItem(col.Name, col.Name, AutocompleteItemKind.Column, $"{table.Name} ({col.DataType})"), score));
                    }
                }
            }

            foreach (var table in schema.Tables)
            {
                string display = table.FullName;
                if (!MatchesPrefix(table.Name, prefix) && !MatchesPrefix(display, prefix)) continue;
                int baseScore = prioritizeTables ? 0 : 12;
                int matchBoost = table.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? 0 : 15;
                candidates.Add((new AutocompleteItem(display, display, AutocompleteItemKind.Table, table.TableType), baseScore + matchBoost));
            }
        }

        if (!prioritizeTables || string.IsNullOrEmpty(prefix) || prefix.Length >= 2)
        {
            foreach (var kw in SqlTokenizer.AllKeywords)
            {
                if (!MatchesPrefix(kw, prefix)) continue;
                int score = kw.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? 14 : 30;
                candidates.Add((new AutocompleteItem(kw, kw, AutocompleteItemKind.Keyword, "keyword"), score));
            }

            foreach (var fn in SqlTokenizer.BuiltInFunctions)
            {
                if (!MatchesPrefix(fn, prefix)) continue;
                int score = fn.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? 18 : 34;
                candidates.Add((new AutocompleteItem(fn, fn + "()", AutocompleteItemKind.Function, "function"), score));
            }
        }

        return candidates
            .OrderBy(c => c.Score)
            .ThenBy(c => c.Item.Label.Length)
            .ThenBy(c => c.Item.Label, StringComparer.OrdinalIgnoreCase)
            .Take(maxItems)
            .Select(c => c.Item)
            .ToList();
    }

    private static IReadOnlyList<AutocompleteItem> BuildKeywordAndTableSuggestions(
        string prefix,
        SchemaMetadataCache? schema,
        int maxItems)
        => BuildGeneralSuggestions("", prefix, schema, prioritizeTables: false, maxItems);

    private static bool MatchesPrefix(string candidate, string prefix)
        => string.IsNullOrEmpty(prefix) ||
           candidate.Contains(prefix, StringComparison.OrdinalIgnoreCase);

    private static bool IsIdentifierChar(char c)
        => char.IsLetterOrDigit(c) || c == '_' || c == '$';

    private static bool IsImmediatelyAfterFromOrJoin(string sql, int wordStart)
    {
        var tokens = SqlTokenizer.Tokenize(sql[..wordStart]);
        for (int i = tokens.Count - 1; i >= 0; i--)
        {
            if (tokens[i].Kind == SqlTokenKind.Whitespace) continue;
            return tokens[i].Kind == SqlTokenKind.Keyword &&
                   (tokens[i].Text.Equals("FROM", StringComparison.OrdinalIgnoreCase) ||
                    tokens[i].Text.Equals("JOIN", StringComparison.OrdinalIgnoreCase));
        }
        return false;
    }

    internal static Dictionary<string, string> ExtractTableAliases(string sql)
    {
        var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var tokens = SqlTokenizer.Tokenize(sql)
            .Where(t => t.Kind is not SqlTokenKind.Whitespace and not SqlTokenKind.Comment)
            .ToList();

        for (int i = 0; i < tokens.Count - 1; i++)
        {
            if (!tokens[i].Text.Equals("FROM", StringComparison.OrdinalIgnoreCase) &&
                !tokens[i].Text.Equals("JOIN", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            int idx = i + 1;
            if (idx >= tokens.Count) continue;

            string tableName = UnwrapIdentifier(tokens[idx].Text);
            // Handle schema.table
            if (idx + 2 < tokens.Count && tokens[idx + 1].Text == ".")
            {
                tableName = UnwrapIdentifier(tokens[idx + 2].Text);
                idx += 2;
            }

            int nextIdx = idx + 1;
            if (nextIdx < tokens.Count && tokens[nextIdx].Text.Equals("AS", StringComparison.OrdinalIgnoreCase))
            {
                nextIdx++;
            }

            if (nextIdx < tokens.Count &&
                tokens[nextIdx].Kind is SqlTokenKind.Identifier or SqlTokenKind.Table)
            {
                string alias = UnwrapIdentifier(tokens[nextIdx].Text);
                if (!string.IsNullOrWhiteSpace(alias))
                {
                    aliases[alias] = tableName;
                }
            }
        }

        return aliases;
    }

    internal static HashSet<string> ExtractReferencedTableNames(string sql)
    {
        var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tokens = SqlTokenizer.Tokenize(sql)
            .Where(t => t.Kind is not SqlTokenKind.Whitespace and not SqlTokenKind.Comment)
            .ToList();

        for (int i = 0; i < tokens.Count - 1; i++)
        {
            if (!tokens[i].Text.Equals("FROM", StringComparison.OrdinalIgnoreCase) &&
                !tokens[i].Text.Equals("JOIN", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            int idx = i + 1;
            if (idx >= tokens.Count) continue;

            string first = UnwrapIdentifier(tokens[idx].Text);
            if (idx + 2 < tokens.Count && tokens[idx + 1].Text == ".")
            {
                string second = UnwrapIdentifier(tokens[idx + 2].Text);
                tables.Add(second);
                tables.Add($"{first}.{second}");
            }
            else
            {
                tables.Add(first);
            }
        }

        return tables;
    }

    private static string UnwrapIdentifier(string raw)
    {
        if (raw.Length >= 2 && raw[0] == '[' && raw[^1] == ']')
            return raw[1..^1].Replace("]]", "]");
        if (raw.Length >= 2 && raw[0] == '"' && raw[^1] == '"')
            return raw[1..^1];
        return raw;
    }
}
