using DataverseTools.Core.Dataverse;
using Microsoft.Xrm.Sdk.Query;

namespace DataverseTools.Tests;

public class FastSearchSqlParserTests
{
    [Fact]
    public void TryParse_SelectFirstSyntax_Succeeds()
    {
        var sql = "SELECT fullname, emailaddress1 FROM contact WHERE statecode = 0 ORDER BY fullname DESC";

        var success = FastSearchSqlParser.TryParse(sql, out var query, out var error);

        Assert.True(success);
        Assert.Null(error);
        Assert.NotNull(query);
        Assert.Equal("contact", query!.EntityLogicalName);
        Assert.False(query.SelectAllColumns);
        Assert.Equal(new[] { "fullname", "emailaddress1" }, query.SelectedColumns);
        Assert.Single(query.Conditions);
        Assert.Equal("statecode", query.Conditions[0].AttributeName);
        Assert.Equal(ConditionOperator.Equal, query.Conditions[0].Operator);
        Assert.Equal(0, query.Conditions[0].Value);
        Assert.Single(query.OrderBy);
        Assert.Equal("fullname", query.OrderBy[0].AttributeName);
        Assert.True(query.OrderBy[0].Descending);
    }

    [Fact]
    public void TryParse_FromFirstSyntax_Succeeds()
    {
        var sql = "FROM contact SELECT fullname, emailaddress1 WHERE statecode = 0 ORDER BY fullname DESC";

        var success = FastSearchSqlParser.TryParse(sql, out var query, out var error);

        Assert.True(success);
        Assert.Null(error);
        Assert.NotNull(query);
        Assert.Equal("contact", query!.EntityLogicalName);
        Assert.Equal(new[] { "fullname", "emailaddress1" }, query.SelectedColumns);
        Assert.Single(query.Conditions);
        Assert.Single(query.OrderBy);
        Assert.Equal("fullname", query.OrderBy[0].AttributeName);
        Assert.True(query.OrderBy[0].Descending);
    }

    [Fact]
    public void TryParse_InvalidSyntax_ReturnsClearError()
    {
        var sql = "CONTACT FROM SELECT";

        var success = FastSearchSqlParser.TryParse(sql, out var query, out var error);

        Assert.False(success);
        Assert.Null(query);
        Assert.NotNull(error);
        Assert.Contains("Expected either", error, StringComparison.OrdinalIgnoreCase);
    }
}
