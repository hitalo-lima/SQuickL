namespace QuickSql.Core.Sql;

/// <summary>
/// Token categories used for DBeaver-inspired syntax coloring and read-only validation.
/// </summary>
public enum SqlTokenKind
{
    Whitespace,
    Comment,
    String,
    Number,
    Keyword,
    Function,
    Table,
    Variable,
    Operator,
    Punctuation,
    Identifier
}

/// <summary>
/// Represents a single lexical token within a SQL string.
/// </summary>
public readonly record struct SqlToken(int Start, int Length, SqlTokenKind Kind, string Text)
{
    public int End => Start + Length;
}

/// <summary>
/// Fast single-pass T-SQL lexical tokenizer for syntax highlighting and read-only validation.
/// </summary>
public static class SqlTokenizer
{
    public static readonly IReadOnlyList<string> AllKeywords =
    [
        "SELECT", "FROM", "WHERE", "AND", "OR", "NOT", "IN", "IS", "NULL", "AS",
        "TOP", "DISTINCT", "ORDER", "BY", "GROUP", "HAVING", "ASC", "DESC",
        "INNER", "LEFT", "RIGHT", "FULL", "OUTER", "CROSS", "JOIN", "ON",
        "UNION", "ALL", "INTERSECT", "EXCEPT", "WITH", "NOLOCK", "READUNCOMMITTED",
        "CASE", "WHEN", "THEN", "ELSE", "END", "BETWEEN", "LIKE", "EXISTS",
        "OFFSET", "FETCH", "NEXT", "FIRST", "ROWS", "ONLY", "OVER", "PARTITION",
        "INTO", "VALUES", "SET", "DECLARE", "BEGIN", "IF", "WHILE", "RETURN",
        "TRUE", "FALSE", "APPLY", "PIVOT", "UNPIVOT", "OPTION", "RECOMPILE"
    ];

    public static readonly IReadOnlyList<string> BuiltInFunctions =
    [
        "COUNT", "SUM", "AVG", "MIN", "MAX", "COALESCE", "ISNULL", "NULLIF",
        "CAST", "CONVERT", "TRY_CAST", "TRY_CONVERT", "GETDATE", "GETUTCDATE",
        "SYSDATETIME", "DATEADD", "DATEDIFF", "DATEPART", "DATENAME", "FORMAT",
        "LEN", "DATALENGTH", "SUBSTRING", "LEFT", "RIGHT", "LTRIM", "RTRIM", "TRIM",
        "UPPER", "LOWER", "REPLACE", "CHARINDEX", "PATINDEX", "CONCAT", "STRING_AGG",
        "ROW_NUMBER", "RANK", "DENSE_RANK", "LAG", "LEAD", "FIRST_VALUE", "LAST_VALUE",
        "ABS", "ROUND", "CEILING", "FLOOR", "IIF", "CHOOSE"
    ];

    private static readonly HashSet<string> KeywordSet = new(AllKeywords, StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> FunctionSet = new(BuiltInFunctions, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Tokenizes T-SQL text. When <paramref name="knownTables"/> is provided, matching identifiers
    /// (and identifiers following FROM/JOIN) are classified as <see cref="SqlTokenKind.Table"/>.
    /// </summary>
    public static List<SqlToken> Tokenize(string sql, IReadOnlySet<string>? knownTables = null)
    {
        var tokens = new List<SqlToken>();
        if (string.IsNullOrEmpty(sql))
        {
            return tokens;
        }

        int i = 0;
        int len = sql.Length;
        bool expectTableName = false;
        string? prevSignificantUpper = null;

        while (i < len)
        {
            char c = sql[i];

            // Whitespace
            if (char.IsWhiteSpace(c))
            {
                int start = i;
                while (i < len && char.IsWhiteSpace(sql[i])) i++;
                tokens.Add(new SqlToken(start, i - start, SqlTokenKind.Whitespace, sql[start..i]));
                continue;
            }

            // Line comment --
            if (c == '-' && i + 1 < len && sql[i + 1] == '-')
            {
                int start = i;
                i += 2;
                while (i < len && sql[i] != '\n' && sql[i] != '\r') i++;
                tokens.Add(new SqlToken(start, i - start, SqlTokenKind.Comment, sql[start..i]));
                continue;
            }

            // Block comment /* ... */
            if (c == '/' && i + 1 < len && sql[i + 1] == '*')
            {
                int start = i;
                i += 2;
                while (i + 1 < len && !(sql[i] == '*' && sql[i + 1] == '/')) i++;
                i = Math.Min(len, i + 2);
                tokens.Add(new SqlToken(start, i - start, SqlTokenKind.Comment, sql[start..i]));
                continue;
            }

            // String literal N'...' or '...'
            if (c == '\'' || ((c == 'N' || c == 'n') && i + 1 < len && sql[i + 1] == '\''))
            {
                int start = i;
                if (c != '\'') i++;
                i++; // opening quote
                while (i < len)
                {
                    if (sql[i] == '\'')
                    {
                        i++;
                        if (i < len && sql[i] == '\'')
                        {
                            i++; // escaped ''
                            continue;
                        }
                        break;
                    }
                    i++;
                }
                tokens.Add(new SqlToken(start, i - start, SqlTokenKind.String, sql[start..i]));
                expectTableName = false;
                prevSignificantUpper = null;
                continue;
            }

            // Bracketed identifier [Table Name]
            if (c == '[')
            {
                int start = i;
                i++;
                while (i < len)
                {
                    if (sql[i] == ']')
                    {
                        i++;
                        if (i < len && sql[i] == ']')
                        {
                            i++;
                            continue;
                        }
                        break;
                    }
                    i++;
                }
                string raw = sql[start..i];
                string unbracketed = raw.Length >= 2 && raw[^1] == ']' ? raw[1..^1].Replace("]]", "]") : raw[1..];
                var kind = IsTableIdentifier(unbracketed, expectTableName, knownTables)
                    ? SqlTokenKind.Table
                    : SqlTokenKind.Identifier;
                tokens.Add(new SqlToken(start, i - start, kind, raw));
                expectTableName = false;
                prevSignificantUpper = unbracketed.ToUpperInvariant();
                continue;
            }

            // Double-quoted identifier "..."
            if (c == '"')
            {
                int start = i;
                i++;
                while (i < len && sql[i] != '"') i++;
                if (i < len) i++;
                string raw = sql[start..i];
                string unquoted = raw.Length >= 2 && raw[^1] == '"' ? raw[1..^1] : raw[1..];
                var kind = IsTableIdentifier(unquoted, expectTableName, knownTables)
                    ? SqlTokenKind.Table
                    : SqlTokenKind.Identifier;
                tokens.Add(new SqlToken(start, i - start, kind, raw));
                expectTableName = false;
                prevSignificantUpper = unquoted.ToUpperInvariant();
                continue;
            }

            // Numbers
            if (char.IsDigit(c))
            {
                int start = i;
                while (i < len && (char.IsDigit(sql[i]) || sql[i] == '.')) i++;
                tokens.Add(new SqlToken(start, i - start, SqlTokenKind.Number, sql[start..i]));
                expectTableName = false;
                prevSignificantUpper = null;
                continue;
            }

            // Variables @var / @@var
            if (c == '@')
            {
                int start = i;
                i++;
                while (i < len && (char.IsLetterOrDigit(sql[i]) || sql[i] == '_' || sql[i] == '@')) i++;
                tokens.Add(new SqlToken(start, i - start, SqlTokenKind.Variable, sql[start..i]));
                expectTableName = false;
                prevSignificantUpper = null;
                continue;
            }

            // Identifiers / Keywords / Functions / Tables
            if (char.IsLetter(c) || c == '_' || c == '#')
            {
                int start = i;
                i++;
                while (i < len && (char.IsLetterOrDigit(sql[i]) || sql[i] == '_')) i++;
                string text = sql[start..i];
                string upper = text.ToUpperInvariant();

                SqlTokenKind kind;
                if (KeywordSet.Contains(upper))
                {
                    kind = SqlTokenKind.Keyword;
                    expectTableName = upper is "FROM" or "JOIN";
                }
                else if (FunctionSet.Contains(upper) && NextNonWhitespaceIs(sql, i, '('))
                {
                    kind = SqlTokenKind.Function;
                    expectTableName = false;
                }
                else if (expectTableName)
                {
                    // Could be schema before '.' (e.g. dbo.Users) or table directly
                    if (i < len && sql[i] == '.')
                    {
                        kind = SqlTokenKind.Identifier;
                        // keep expectTableName true so the token after '.' is highlighted as Table
                    }
                    else
                    {
                        kind = SqlTokenKind.Table;
                        expectTableName = false;
                    }
                }
                else if (knownTables is not null && knownTables.Contains(text))
                {
                    kind = SqlTokenKind.Table;
                }
                else
                {
                    kind = SqlTokenKind.Identifier;
                }

                tokens.Add(new SqlToken(start, i - start, kind, text));
                prevSignificantUpper = upper;
                continue;
            }

            // Punctuation & Operators
            if (c is '(' or ')' or ',' or ';' or '.')
            {
                tokens.Add(new SqlToken(i, 1, SqlTokenKind.Punctuation, sql[i..(i + 1)]));
                if (c != '.')
                {
                    expectTableName = false;
                }
                // Comma after table in FROM t1, t2
                if (c == ',' && prevSignificantUpper is not null)
                {
                    // keep simple: do not force table mode blindly inside SELECT list
                }
                i++;
                prevSignificantUpper = null;
                continue;
            }

            // Multi-char operators (<>, !=, <=, >=, +=, etc.)
            int opStart = i;
            i++;
            if (i < len && sql[opStart] is '<' or '>' or '!' or '=' && sql[i] is '=' or '>')
            {
                i++;
            }
            tokens.Add(new SqlToken(opStart, i - opStart, SqlTokenKind.Operator, sql[opStart..i]));
            expectTableName = false;
            prevSignificantUpper = null;
        }

        return tokens;
    }

    private static bool IsTableIdentifier(string name, bool expectTableName, IReadOnlySet<string>? knownTables)
        => expectTableName || (knownTables is not null && knownTables.Contains(name));

    private static bool NextNonWhitespaceIs(string sql, int index, char expected)
    {
        while (index < sql.Length && char.IsWhiteSpace(sql[index])) index++;
        return index < sql.Length && sql[index] == expected;
    }
}
