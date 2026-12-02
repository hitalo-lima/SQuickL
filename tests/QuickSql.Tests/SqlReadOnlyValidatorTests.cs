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
    [InlineData("SELECT * FROM [Delete]")]
    [InlineData("SELECT * FROM dbo.Users WITH (NOLOCK)")]
    [InlineData("SELECT * FROM dbo.Users WITH (READUNCOMMITTED, READPAST)")]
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
    [InlineData("SELECT * FROM OPENQUERY(SRV, 'DELETE FROM dbo.X')")]
    [InlineData("SELECT * FROM Users WITH (UPDLOCK)")]
    [InlineData("SELECT * FROM Users WITH (UPDLOCK, HOLDLOCK)")]
    [InlineData("SELECT * FROM Users WITH (XLOCK)")]
    [InlineData("SELECT * FROM Users WITH (TABLOCK)")]
    [InlineData("SELECT * FROM Users WITH (TABLOCKX)")]
    public void Validate_BlocksWriteOrDangerousQueries(string sql)
    {
        var result = SqlReadOnlyValidator.Validate(sql);
        Assert.False(result.IsValid);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [Theory]
    [InlineData("SELECT TOP 50 * FROM Users", true)]
    [InlineData("SELECT DISTINCT TOP 10 Id FROM Users", true)]
    [InlineData("SELECT * FROM Users ORDER BY Id OFFSET 0 ROWS FETCH NEXT 20 ROWS ONLY", true)]
    [InlineData("SELECT * FROM Users ORDER BY 1 OFFSET 0 ROWS", false)]
    [InlineData("SELECT 1 AS top", false)]
    [InlineData("SELECT t.top FROM Users t", false)]
    [InlineData("SELECT * FROM Users", false)]
    public void Validate_DetectsExplicitLimit(string sql, bool expectedExplicitLimit)
    {
        var result = SqlReadOnlyValidator.Validate(sql);
        Assert.True(result.IsValid);
        Assert.Equal(expectedExplicitLimit, result.HasExplicitLimit);
    }
}
