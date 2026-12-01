using QuickSql.Core.Security;
using Xunit;

namespace QuickSql.Tests;

public sealed class SqlReadOnlyValidatorTests
{
    [Theory]
    [InlineData("SELECT * FROM dbo.Users")]
    [InlineData("  -- comment\nSELECT TOP 10 Id, Name FROM Users")]
    [InlineData("/* block */ WITH Cte AS (SELECT 1 AS X) SELECT * FROM Cte")]
    [InlineData("SELECT * FROM Logs WHERE Action = 'DELETE' AND Note = '-- DROP TABLE'")]
    [InlineData("SELECT [Delete], [UpdateDate] FROM [ExecHistory]")]
    public void Validate_AllowsValidReadOnlyQueries(string sql)
    {
        var result = SqlReadOnlyValidator.Validate(sql);
        Assert.True(result.IsValid, result.ErrorMessage);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   -- only comment")]
    [InlineData("INSERT INTO Users (Name) VALUES ('a')")]
    [InlineData("UPDATE Users SET Name = 'b'")]
    [InlineData("DELETE FROM Users WHERE Id = 1")]
    [InlineData("DROP TABLE Users")]
    [InlineData("ALTER TABLE Users ADD Col INT")]
    [InlineData("TRUNCATE TABLE Users")]
    [InlineData("EXEC sp_who2")]
    [InlineData("EXECUTE dbo.MyProc")]
    [InlineData("SELECT * INTO #TempUsers FROM Users")]
    [InlineData("SELECT * FROM Users; DELETE FROM Users")]
    public void Validate_BlocksWriteOrDangerousQueries(string sql)
    {
        var result = SqlReadOnlyValidator.Validate(sql);
        Assert.False(result.IsValid);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [Theory]
    [InlineData("SELECT TOP 50 * FROM Users", true)]
    [InlineData("SELECT * FROM Users ORDER BY Id OFFSET 0 ROWS FETCH NEXT 20 ROWS ONLY", true)]
    [InlineData("SELECT * FROM Users", false)]
    public void Validate_DetectsExplicitLimit(string sql, bool expectedExplicitLimit)
    {
        var result = SqlReadOnlyValidator.Validate(sql);
        Assert.True(result.IsValid);
        Assert.Equal(expectedExplicitLimit, result.HasExplicitLimit);
    }
}
