using DataverseTools.Core.Csv;
using Microsoft.Xrm.Sdk;

namespace DataverseTools.Tests;

public class CsvParserTests
{
    [Fact]
    public void ParseFile_WithHeader_AllowsHeaderAndTypedAccess()
    {
        var filePath = CreateTempCsv("name,employeeCount\nContoso,120\n");

        try
        {
            var parser = new CsvParser();
            var document = parser.ParseFile(filePath, new CsvParseOptions { HasHeader = true });

            Assert.True(document.HasHeader);
            Assert.Single(document.Rows);
            Assert.Equal("Contoso", document.Rows[0].Get<string>("name"));
            Assert.Equal(120, document.Rows[0].Get<int>("employeeCount"));
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public void ParseFile_WithoutHeader_UsesIndexAccess()
    {
        var filePath = CreateTempCsv("Contoso,120\n");

        try
        {
            var parser = new CsvParser();
            var document = parser.ParseFile(filePath, new CsvParseOptions { HasHeader = false });

            Assert.False(document.HasHeader);
            Assert.Single(document.Rows);
            Assert.Equal("Contoso", document.Rows[0].Get<string>(0));
            Assert.Equal(120, document.Rows[0].Get<int>(1));
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public void ParseFile_WithoutHeader_HeaderAccessorThrows()
    {
        var filePath = CreateTempCsv("Contoso,120\n");

        try
        {
            var parser = new CsvParser();
            var document = parser.ParseFile(filePath, new CsvParseOptions { HasHeader = false });

            var exception = Assert.Throws<InvalidOperationException>(() => document.Rows[0].Get("name"));
            Assert.Contains("does not include headers", exception.Message);
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public void ParseFile_WithHeader_SupportsDataverseTypedValues()
    {
        var entityId = Guid.NewGuid();
        var filePath = CreateTempCsv($"revenue,status,owner,id\n1234.56,100000001,systemuser|{entityId},{entityId}\n");

        try
        {
            var parser = new CsvParser();
            var document = parser.ParseFile(filePath, new CsvParseOptions { HasHeader = true });
            var row = document.Rows[0];

            var money = row.Get<Money>("revenue");
            var status = row.Get<OptionSetValue>("status");
            var owner = row.Get<EntityReference>("owner");
            var id = row.Get<Guid>("id");

            Assert.NotNull(money);
            Assert.Equal(1234.56m, money!.Value);

            Assert.NotNull(status);
            Assert.Equal(100000001, status!.Value);

            Assert.NotNull(owner);
            Assert.Equal("systemuser", owner!.LogicalName);
            Assert.Equal(entityId, owner.Id);

            Assert.Equal(entityId, id);
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public void ParseFile_WithHeader_EntityReferenceInvalidFormat_Throws()
    {
        var filePath = CreateTempCsv("owner\ninvalid-reference\n");

        try
        {
            var parser = new CsvParser();
            var document = parser.ParseFile(filePath, new CsvParseOptions { HasHeader = true });

            var exception = Assert.Throws<FormatException>(() => document.Rows[0].Get<EntityReference>("owner"));
            Assert.Contains("EntityReference must be", exception.Message);
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    private static string CreateTempCsv(string content)
    {
        var filePath = Path.Combine(Path.GetTempPath(), $"dvt-csv-{Guid.NewGuid():N}.csv");
        File.WriteAllText(filePath, content);
        return filePath;
    }
}
