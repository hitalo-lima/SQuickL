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
        "WRITETEXT", "UPDATETEXT", "SHUTDOWN", "RECONFIGURE", "KILL",
        "SP_EXECUTESQL", "XP_CMDSHELL"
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
            if (token.Kind is SqlTokenKind.Keyword or SqlTokenKind.Identifier or SqlTokenKind.Function)
            {
                if (BlockedKeywords.Contains(token.Text))
                {
                    return SqlValidationResult.Fail(
                        $"Comando bloqueado no modo somente leitura: '{token.Text.ToUpperInvariant()}'.");
                }

                // Block SELECT ... INTO <table_or_temp> (creates/writes a table in T-SQL)
                if (token.Text.Equals("INTO", StringComparison.OrdinalIgnoreCase))
                {
                    return SqlValidationResult.Fail(
                        "Comando 'SELECT ... INTO' bloqueado no modo somente leitura.");
                }

                if (token.Text.Equals("TOP", StringComparison.OrdinalIgnoreCase) ||
                    token.Text.Equals("OFFSET", StringComparison.OrdinalIgnoreCase))
                {
                    hasExplicitLimit = true;
                }
            }
        }

        return SqlValidationResult.Ok(hasExplicitLimit);
    }
}
