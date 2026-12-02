using QuickSql.Core.Sql;

namespace QuickSql.Core.Security;

/// <summary>
/// Validation outcome for read-only SQL checks.
/// </summary>
public sealed record SqlValidationResult(bool IsValid, string? ErrorMessage, bool HasExplicitLimit)
{
    public static SqlValidationResult Ok(bool hasExplicitLimit) => new(true, null, hasExplicitLimit);
    public static SqlValidationResult Fail(string message) => new(false, message, false);
}

/// <summary>
/// Validates that user SQL is strictly read-only (SELECT / WITH CTE),
/// blocking write/DDL/execution statements while ignoring comments, string literals,
/// and bracketed identifiers.
/// </summary>
public static class SqlReadOnlyValidator
{
    private static readonly HashSet<string> BlockedKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "INSERT", "UPDATE", "DELETE", "DROP", "ALTER", "TRUNCATE",
        "EXEC", "EXECUTE", "MERGE", "CREATE", "GRANT", "REVOKE", "DENY",
        "BACKUP", "RESTORE", "DBCC", "BULK", "OPENROWSET", "OPENDATASOURCE",
        "OPENQUERY", "WRITETEXT", "UPDATETEXT", "SHUTDOWN", "RECONFIGURE", "KILL",
        "SP_EXECUTESQL", "XP_CMDSHELL"
    };

    private static readonly HashSet<string> BlockedLockHints = new(StringComparer.OrdinalIgnoreCase)
    {
        "UPDLOCK", "XLOCK", "HOLDLOCK", "TABLOCK", "TABLOCKX"
    };

    public static SqlValidationResult Validate(string? sql)
    {
        if (string.IsNullOrWhiteSpace(sql))
        {
            return SqlValidationResult.Fail("Digite uma consulta SELECT para executar.");
        }

        var tokens = SqlTokenizer.Tokenize(sql);
        var meaningful = new List<SqlToken>(tokens.Count);
        foreach (var token in tokens)
        {
            if (token.Kind is SqlTokenKind.Whitespace or SqlTokenKind.Comment)
            {
                continue;
            }
            meaningful.Add(token);
        }

        if (meaningful.Count == 0)
        {
            return SqlValidationResult.Fail("Digite uma consulta SELECT para executar.");
        }

        // Skip optional leading semicolons or parentheses when checking statement start
        int firstIdx = 0;
        while (firstIdx < meaningful.Count && (meaningful[firstIdx].Text == ";" || meaningful[firstIdx].Text == "("))
        {
            firstIdx++;
        }

        if (firstIdx >= meaningful.Count)
        {
            return SqlValidationResult.Fail("Digite uma consulta SELECT para executar.");
        }

        var firstToken = meaningful[firstIdx];
        if (!firstToken.Text.Equals("SELECT", StringComparison.OrdinalIgnoreCase) &&
            !firstToken.Text.Equals("WITH", StringComparison.OrdinalIgnoreCase))
        {
            return SqlValidationResult.Fail(
                $"Apenas consultas de leitura (SELECT ou WITH) são permitidas. Comando encontrado: '{firstToken.Text}'.");
        }

        bool hasExplicitLimit = false;
        bool expectStatementStart = false;

        for (int i = 0; i < meaningful.Count; i++)
        {
            var token = meaningful[i];

            if (token.Text == ";")
            {
                expectStatementStart = true;
                continue;
            }

            if (expectStatementStart)
            {
                if (token.Text == "(") continue;
                if (!token.Text.Equals("SELECT", StringComparison.OrdinalIgnoreCase) &&
                    !token.Text.Equals("WITH", StringComparison.OrdinalIgnoreCase))
                {
                    return SqlValidationResult.Fail(
                        $"Apenas consultas SELECT/WITH são permitidas. Bloco não permitido após ';': '{token.Text}'.");
                }
                expectStatementStart = false;
            }

            // Only inspect unbracketed/unquoted word tokens for blocked commands
            bool isUnquotedWord = token.Kind is SqlTokenKind.Keyword or SqlTokenKind.Identifier or SqlTokenKind.Function ||
                                  (token.Kind == SqlTokenKind.Table &&
                                   !token.Text.StartsWith('[') &&
                                   !token.Text.StartsWith('"'));
            if (isUnquotedWord)
            {
                if (BlockedKeywords.Contains(token.Text))
                {
                    return SqlValidationResult.Fail(
                        $"Comando bloqueado no modo somente leitura: '{token.Text.ToUpperInvariant()}'.");
                }

                if (BlockedLockHints.Contains(token.Text))
                {
                    return SqlValidationResult.Fail(
                        $"Hint de bloqueio '{token.Text.ToUpperInvariant()}' bloqueado no modo somente leitura.");
                }

                // Block SELECT ... INTO <table_or_temp> (creates/writes a table in T-SQL)
                if (token.Text.Equals("INTO", StringComparison.OrdinalIgnoreCase))
                {
                    return SqlValidationResult.Fail(
                        "Comando 'SELECT ... INTO' bloqueado no modo somente leitura.");
                }

                if (token.Text.Equals("TOP", StringComparison.OrdinalIgnoreCase) &&
                    IsSelectTopClause(meaningful, i))
                {
                    hasExplicitLimit = true;
                }
                else if (token.Text.Equals("OFFSET", StringComparison.OrdinalIgnoreCase) &&
                         HasFetchClauseInStatement(meaningful, i))
                {
                    hasExplicitLimit = true;
                }
            }
        }

        return SqlValidationResult.Ok(hasExplicitLimit);
    }

    private static bool IsSelectTopClause(List<SqlToken> meaningful, int topIndex)
    {
        if (topIndex < 1)
        {
            return false;
        }

        var prev = meaningful[topIndex - 1];
        if (prev.Text.Equals("SELECT", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return topIndex >= 2 &&
               (prev.Text.Equals("DISTINCT", StringComparison.OrdinalIgnoreCase) ||
                prev.Text.Equals("ALL", StringComparison.OrdinalIgnoreCase)) &&
               meaningful[topIndex - 2].Text.Equals("SELECT", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasFetchClauseInStatement(List<SqlToken> meaningful, int offsetIndex)
    {
        for (int j = offsetIndex + 1; j < meaningful.Count; j++)
        {
            if (meaningful[j].Text == ";")
            {
                break;
            }

            if (meaningful[j].Text.Equals("FETCH", StringComparison.OrdinalIgnoreCase) &&
                j + 1 < meaningful.Count &&
                (meaningful[j + 1].Text.Equals("NEXT", StringComparison.OrdinalIgnoreCase) ||
                 meaningful[j + 1].Text.Equals("FIRST", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }
}
