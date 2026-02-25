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
        Assert.Equal(new[] { "fullname", "emailaddress1" }, query.SelectedColumns.Select(column => column.OutputName));
        Assert.Single(query.Conditions);
        Assert.Null(query.Conditions[0].EntityName);
        Assert.Equal("statecode", query.Conditions[0].AttributeName);
        Assert.Equal(ConditionOperator.Equal, query.Conditions[0].Operator);
        Assert.Equal(0, query.Conditions[0].Value);
        Assert.Single(query.OrderBy);
        Assert.Null(query.OrderBy[0].EntityName);
        Assert.Equal("fullname", query.OrderBy[0].AttributeName);
        Assert.True(query.OrderBy[0].Descending);
        Assert.Empty(query.Joins);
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
        Assert.Equal(new[] { "fullname", "emailaddress1" }, query.SelectedColumns.Select(column => column.OutputName));
        Assert.Single(query.Conditions);
        Assert.Single(query.OrderBy);
        Assert.Equal("fullname", query.OrderBy[0].AttributeName);
        Assert.True(query.OrderBy[0].Descending);
        Assert.Empty(query.Joins);
    }

    [Fact]
    public void TryParse_JoinSyntax_Succeeds()
    {
        var sql = "SELECT contact.fullname, account.name FROM contact INNER JOIN account ON account.primarycontactid = contact.contactid WHERE account.statecode = 0 ORDER BY account.name ASC";

        var success = FastSearchSqlParser.TryParse(sql, out var query, out var error);

        Assert.True(success);
        Assert.Null(error);
        Assert.NotNull(query);
        Assert.Equal("contact", query!.EntityLogicalName);
        Assert.Equal(new[] { "contact.fullname", "account.name" }, query.SelectedColumns.Select(column => column.OutputName));
        Assert.Equal("account", query.SelectedColumns[1].SourceEntity);
        Assert.Single(query.Joins);
        Assert.Equal("account", query.Joins[0].EntityLogicalName);
        Assert.Equal("account", query.Joins[0].Alias);
        Assert.Equal("contact", query.Joins[0].FromEntity);
        Assert.Equal("contactid", query.Joins[0].FromAttribute);
        Assert.Equal("primarycontactid", query.Joins[0].ToAttribute);
        Assert.Single(query.Conditions);
        Assert.Equal("account", query.Conditions[0].EntityName);
        Assert.Equal("statecode", query.Conditions[0].AttributeName);
        Assert.Single(query.OrderBy);
        Assert.Equal("account", query.OrderBy[0].EntityName);
        Assert.Equal("name", query.OrderBy[0].AttributeName);
    }

    [Fact]
    public void TryParse_JoinWithoutQualifiedOnFields_Fails()
    {
        var sql = "SELECT fullname FROM contact INNER JOIN account ON primarycontactid = contactid";

        var success = FastSearchSqlParser.TryParse(sql, out var query, out var error);

        Assert.False(success);
        Assert.Null(query);
        Assert.NotNull(error);
        Assert.Contains("JOIN", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TryParse_ChainedJoinWithAliases_Succeeds()
    {
        var sql = "SELECT contact.fullname, a.name, o.name FROM contact INNER JOIN account a ON a.primarycontactid = contact.contactid INNER JOIN opportunity o ON o.parentaccountid = a.accountid WHERE o.statecode = 0 ORDER BY o.name DESC";

        var success = FastSearchSqlParser.TryParse(sql, out var query, out var error);

        Assert.True(success);
        Assert.Null(error);
        Assert.NotNull(query);
        Assert.Equal("contact", query!.EntityLogicalName);
        Assert.Equal(2, query.Joins.Count);
        Assert.Equal("account", query.Joins[0].EntityLogicalName);
        Assert.Equal("a", query.Joins[0].Alias);
        Assert.Equal("contact", query.Joins[0].FromEntity);
        Assert.Equal("opportunity", query.Joins[1].EntityLogicalName);
        Assert.Equal("o", query.Joins[1].Alias);
        Assert.Equal("a", query.Joins[1].FromEntity);
        Assert.Equal("accountid", query.Joins[1].FromAttribute);
        Assert.Equal("parentaccountid", query.Joins[1].ToAttribute);
        Assert.Single(query.Conditions);
        Assert.Equal("o", query.Conditions[0].EntityName);
        Assert.Single(query.OrderBy);
        Assert.Equal("o", query.OrderBy[0].EntityName);
        Assert.True(query.OrderBy[0].Descending);
    }

    [Fact]
    public void TryParse_ChainedJoinUnknownSource_Fails()
    {
        var sql = "SELECT fullname FROM contact INNER JOIN account a ON a.primarycontactid = contact.contactid INNER JOIN opportunity o ON o.parentaccountid = missing.accountid";

        var success = FastSearchSqlParser.TryParse(sql, out var query, out var error);

        Assert.False(success);
        Assert.Null(query);
        Assert.NotNull(error);
        Assert.Contains("JOIN source", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TryParse_FromBaseAlias_Succeeds()
    {
        var sql = "FROM contact c INNER JOIN account a ON a.primarycontactid = c.contactid SELECT c.fullname, c.emailaddress1, a.name WHERE a.statecode = 0 ORDER BY a.name ASC";

        var success = FastSearchSqlParser.TryParse(sql, out var query, out var error);

        Assert.True(success);
        Assert.Null(error);
        Assert.NotNull(query);
        Assert.Equal("contact", query!.EntityLogicalName);
        Assert.Equal("c", query.BaseAlias);
        Assert.Equal(new[] { "c.fullname", "c.emailaddress1", "a.name" }, query.SelectedColumns.Select(column => column.OutputName));
        Assert.Equal("c", query.SelectedColumns[0].SourceEntity);
        Assert.Single(query.Joins);
        Assert.Equal("contact", query.Joins[0].FromEntity);
        Assert.Equal("a", query.Joins[0].Alias);
        Assert.Single(query.Conditions);
        Assert.Equal("a", query.Conditions[0].EntityName);
        Assert.Single(query.OrderBy);
        Assert.Equal("a", query.OrderBy[0].EntityName);
    }

    [Fact]
    public void TryParse_SelectAliases_Succeeds()
    {
        var sql = "FROM contact SELECT fullname AS \"Full Name\", emailaddress1 AS \"Email Address\" ORDER BY fullname DESC";

        var success = FastSearchSqlParser.TryParse(sql, out var query, out var error);

        Assert.True(success);
        Assert.Null(error);
        Assert.NotNull(query);
        Assert.Equal("contact", query!.EntityLogicalName);
        Assert.Equal(2, query.SelectedColumns.Count);
        Assert.Equal("Full Name", query.SelectedColumns[0].OutputName);
        Assert.Equal("fullname", query.SelectedColumns[0].AttributeName);
        Assert.Equal("Email Address", query.SelectedColumns[1].OutputName);
        Assert.Equal("emailaddress1", query.SelectedColumns[1].AttributeName);
        Assert.Single(query.OrderBy);
        Assert.Equal("fullname", query.OrderBy[0].AttributeName);
        Assert.True(query.OrderBy[0].Descending);
    }

    [Fact]
    public void TryParse_JoinSelectAliases_Succeeds()
    {
        var sql = "FROM contact c INNER JOIN account a ON a.primarycontactid = c.contactid SELECT c.fullname AS \"Full Name\", c.emailaddress1 AS \"Email\", a.name AS \"Account Name\" WHERE a.statecode = 0 ORDER BY a.name ASC";

        var success = FastSearchSqlParser.TryParse(sql, out var query, out var error);

        Assert.True(success);
        Assert.Null(error);
        Assert.NotNull(query);
        Assert.Equal(3, query!.SelectedColumns.Count);
        Assert.Equal("Full Name", query.SelectedColumns[0].OutputName);
        Assert.Equal("Email", query.SelectedColumns[1].OutputName);
        Assert.Equal("Account Name", query.SelectedColumns[2].OutputName);
        Assert.Equal("c", query.SelectedColumns[0].SourceEntity);
        Assert.Equal("a", query.SelectedColumns[2].SourceEntity);
    }

    [Fact]
    public void TryParse_JoinSelectAliases_Multiline_Succeeds()
    {
        var sql = """
                  FROM contact c INNER JOIN account a
                    ON a.primarycontactid = c.contactid
                  SELECT c.fullname AS "Full Name", c.emailaddress1 AS "Email", a.name AS "Account Name"
                   WHERE a.statecode = 0
                   ORDER BY a.name ASC
                  """;

        var success = FastSearchSqlParser.TryParse(sql, out var query, out var error);

        Assert.True(success);
        Assert.Null(error);
        Assert.NotNull(query);
        Assert.Equal(3, query!.SelectedColumns.Count);
        Assert.Equal("Full Name", query.SelectedColumns[0].OutputName);
        Assert.Equal("Email", query.SelectedColumns[1].OutputName);
        Assert.Equal("Account Name", query.SelectedColumns[2].OutputName);
    }

    [Fact]
    public void TryParse_GroupByWithAggregate_Succeeds()
    {
        var sql = "FROM opportunity o INNER JOIN account a ON a.accountid = o.parentaccountid SELECT a.name AS \"Account Name\", SUM(o.estimatedvalue) AS \"Total\", COUNT(o.opportunityid) AS \"Count\" WHERE o.statecode = 0 GROUP BY a.name ORDER BY a.name ASC";

        var success = FastSearchSqlParser.TryParse(sql, out var query, out var error);

        Assert.True(success);
        Assert.Null(error);
        Assert.NotNull(query);
        Assert.True(query!.IsAggregateQuery);
        Assert.Single(query.GroupBy);
        Assert.Equal("a", query.GroupBy[0].SourceEntity);
        Assert.Equal("name", query.GroupBy[0].AttributeName);
        Assert.Equal(FastSearchAggregateFunction.None, query.SelectedColumns[0].AggregateFunction);
        Assert.Equal(FastSearchAggregateFunction.Sum, query.SelectedColumns[1].AggregateFunction);
        Assert.Equal(FastSearchAggregateFunction.Count, query.SelectedColumns[2].AggregateFunction);
    }

    [Fact]
    public void TryParse_GroupByWithoutAggregate_Fails()
    {
        var sql = "FROM account SELECT name GROUP BY name ORDER BY name ASC";

        var success = FastSearchSqlParser.TryParse(sql, out var query, out var error);

        Assert.False(success);
        Assert.Null(query);
        Assert.NotNull(error);
        Assert.Contains("GROUP BY requires", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TryParse_AggregateWithNonGroupedColumn_Fails()
    {
        var sql = "FROM opportunity o SELECT o.name, SUM(o.estimatedvalue) AS \"Total\" GROUP BY o.parentaccountid";

        var success = FastSearchSqlParser.TryParse(sql, out var query, out var error);

        Assert.False(success);
        Assert.Null(query);
        Assert.NotNull(error);
        Assert.Contains("must be included in GROUP BY", error, StringComparison.OrdinalIgnoreCase);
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
