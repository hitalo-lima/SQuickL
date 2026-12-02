using QuickSql.Core.Filtering;
using QuickSql.Core.Formatting;
using QuickSql.Core.Models;
using QuickSql.Core.Security;
using QuickSql.Core.Storage;
using Xunit;

namespace QuickSql.Tests;

public sealed class StorageFilteringAndSecurityTests
{
    [Fact]
    public void Dpapi_ProtectsAndUnprotectsRoundTrip()
    {
        if (!OperatingSystem.IsWindows()) return;

        const string secret = "Server=172.17.0.2;Password=SuperSecret#123;";
        string encrypted = DpapiSecretProtector.Protect(secret);

        Assert.StartsWith("dpapi:", encrypted);
        Assert.NotEqual(secret, encrypted);
        Assert.Equal(encrypted, DpapiSecretProtector.Protect(encrypted));
        Assert.Equal(secret, DpapiSecretProtector.Unprotect(encrypted));
    }

    [Fact]
    public void SettingsStore_LoadMigratesPlaintextSecretsToDpapi()
    {
        if (!OperatingSystem.IsWindows()) return;

        string tempDir = Path.Combine(Path.GetTempPath(), "QuickSqlSettingsTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string settingsPath = Path.Combine(tempDir, "config.json");
            const string rawPassword = "PlainPassword!123";
            const string rawConnStr = "Server=localhost;Database=Test;User Id=sa;Password=PlainPassword!123;";

            var legacySettings = new AppSettings
            {
                Connections =
                [
                    new ConnectionProfile
                    {
                        Name = "Legacy",
                        Server = "localhost",
                        Database = "Test",
                        AuthMode = AuthMode.SqlAuthentication,
                        Username = "reader",
                        EncryptedPassword = rawPassword,
                        EncryptedCustomConnectionString = rawConnStr
                    }
                ]
            };

            var store = new SettingsStore(settingsPath);
            store.Save(legacySettings);

            var loaded = store.Load();
            Assert.Single(loaded.Connections);

            var conn = loaded.Connections[0];
            Assert.True(DpapiSecretProtector.IsProtected(conn.EncryptedPassword));
            Assert.True(DpapiSecretProtector.IsProtected(conn.EncryptedCustomConnectionString));
            Assert.Equal(rawPassword, DpapiSecretProtector.Unprotect(conn.EncryptedPassword));
            Assert.Equal(rawConnStr, DpapiSecretProtector.Unprotect(conn.EncryptedCustomConnectionString));

            string persistedJson = File.ReadAllText(settingsPath);
            Assert.DoesNotContain(rawPassword, persistedJson);
            Assert.Contains("dpapi:", persistedJson);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task QueryCacheStore_SavesAndLoadsJsonResult()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "QuickSqlTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new QueryCacheStore(tempDir);
            var table = new QueryResultTable
            {
                Columns = [new ResultColumn("Id", "int", true), new ResultColumn("Nome", "varchar", false)],
                Rows = [["1", "Camiseta"], ["2", null]],
                ExecutedAt = DateTimeOffset.UtcNow,
                ElapsedMs = 24,
                Truncated = false
            };

            await store.SaveAsync("q1", "conn1", "SELECT Id, Nome FROM Produtos", table);
            var loaded = await store.LoadAsync("q1");

            Assert.NotNull(loaded);
            Assert.Equal(2, loaded!.Rows.Count);
            Assert.Equal("Camiseta", loaded.Rows[0][1]);
            Assert.Null(loaded.Rows[1][1]);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void ResultFilter_SearchesAllColumnsWithMultiTermAnd()
    {
        var table = new QueryResultTable
        {
            Columns = [new ResultColumn("Id", "int", true), new ResultColumn("Nome", "varchar", false), new ResultColumn("Status", "varchar", false)],
            Rows =
            [
                ["101", "Calça Jeans", "Ativo"],
                ["102", "Camiseta Azul", "Cancelado"],
                ["103", "Camiseta Preta", "Ativo"]
            ]
        };

        var match = ResultFilter.FilterRowIndices(table, "camiseta ativo");
        Assert.Single(match);
        Assert.Equal(2, match[0]);
    }

    [Fact]
    public void ClipboardFormatter_FormatsTsvAndCsvCorrectly()
    {
        var cols = new[]
        {
            new ResultColumn("Id", "int", true),
            new ResultColumn("Desc", "varchar", false)
        };
        var row = new string?[] { "1", "Item \"Especial\", A" };

        string tsv = ClipboardFormatter.FormatRowAsTsv(cols, row, includeHeader: false);
        Assert.Equal("1\tItem \"Especial\", A", tsv);

        string csv = ClipboardFormatter.FormatRowAsCsv(cols, row, includeHeader: true);
        Assert.Contains("Id,Desc", csv);
        Assert.Contains("1,\"Item \"\"Especial\"\", A\"", csv);
    }
}
