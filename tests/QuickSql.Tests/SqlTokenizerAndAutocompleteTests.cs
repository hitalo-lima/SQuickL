using QuickSql.Core.Models;
using QuickSql.Core.Sql;
using Xunit;

namespace QuickSql.Tests;

public sealed class SqlTokenizerAndAutocompleteTests
{
    [Fact]
    public void Tokenize_ClassifiesKeywordsTablesStringsNumbersComments()
    {
        var knownTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Orders" };
        string sql = "-- fetch\nSELECT COUNT(*) FROM dbo.Orders WHERE Total > 100 AND Status = 'OK''s'";

        var tokens = SqlTokenizer.Tokenize(sql, knownTables);

        Assert.Contains(tokens, t => t.Kind == SqlTokenKind.Comment && t.Text == "-- fetch");
        Assert.Contains(tokens, t => t.Kind == SqlTokenKind.Keyword && t.Text == "SELECT");
        Assert.Contains(tokens, t => t.Kind == SqlTokenKind.Function && t.Text == "COUNT");
        Assert.Contains(tokens, t => t.Kind == SqlTokenKind.Table && t.Text == "Orders");
        Assert.Contains(tokens, t => t.Kind == SqlTokenKind.Number && t.Text == "100");
        Assert.Contains(tokens, t => t.Kind == SqlTokenKind.String && t.Text == "'OK''s'");
    }

    [Fact]
    public void Autocomplete_SuggestsKeywordsAndTables()
    {
        var schema = new SchemaMetadataCache
        {
            ConnectionId = "c1",
            Tables =
            [
                new TableSchemaInfo
                {
                    Schema = "dbo",
                    Name = "Produtos",
                    Columns =
                    [
                        new ColumnSchemaInfo { Name = "Codigo", DataType = "varchar" },
                        new ColumnSchemaInfo { Name = "Descricao", DataType = "varchar" }
                    ]
                }
            ]
        };

        string sql = "SELECT * FROM pro";
        var res = SqlAutocompleteEngine.Suggest(sql, sql.Length, schema);

        Assert.Equal(14, res.ReplaceStart);
        Assert.Equal(3, res.ReplaceLength);
        Assert.Contains(res.Items, i => i.Kind == AutocompleteItemKind.Table && i.InsertText == "Produtos");
    }

    [Fact]
    public void Autocomplete_SuggestsColumnsForTableAlias()
    {
        var schema = new SchemaMetadataCache
        {
            ConnectionId = "c1",
            Tables =
            [
                new TableSchemaInfo
                {
                    Schema = "dbo",
                    Name = "Clientes",
                    Columns =
                    [
                        new ColumnSchemaInfo { Name = "ClienteId", DataType = "int" },
                        new ColumnSchemaInfo { Name = "NomeFantasia", DataType = "varchar" }
                    ]
                }
            ]
        };

        string sql = "SELECT c.nom FROM dbo.Clientes c";
        int caret = "SELECT c.nom".Length;
        var res = SqlAutocompleteEngine.Suggest(sql, caret, schema);

        Assert.Equal("SELECT c.".Length, res.ReplaceStart);
        Assert.Equal(3, res.ReplaceLength);
        Assert.Contains(res.Items, i => i.Kind == AutocompleteItemKind.Column && i.InsertText == "NomeFantasia");
    }
}
