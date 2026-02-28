using System.Reflection;
using DataverseTools.Core.Commands.Core;
using DataverseTools.Core.Dataverse;

namespace DataverseTools.Tests;

public class AuditHistoryViewerQueryValidationTests
{
    [Fact]
    public void ValidateSearchQuery_AllowsUpToTenSelectedFields()
    {
        var sql = "FROM audit SELECT createdon,operation,action,userid,objectid,objecttypecode,transactionid,auditid,attributemask,changedata ORDER BY createdon DESC";
        var success = FastSearchSqlParser.TryParse(sql, out var query, out var error);

        Assert.True(success, error);
        Assert.NotNull(query);

        var validateSearchQuery = GetValidateSearchQueryMethod();
        var exception = Record.Exception(() => validateSearchQuery.Invoke(null, [query!]));
        Assert.Null(exception);
    }

    [Fact]
    public void ValidateSearchQuery_WhenMoreThanTenSelectedFields_Throws()
    {
        var sql = "FROM audit SELECT createdon,operation,action,userid,objectid,objecttypecode,transactionid,auditid,attributemask,changedata,regardingobjectid ORDER BY createdon DESC";
        var success = FastSearchSqlParser.TryParse(sql, out var query, out var error);

        Assert.True(success, error);
        Assert.NotNull(query);

        var validateSearchQuery = GetValidateSearchQueryMethod();
        var exception = Assert.Throws<TargetInvocationException>(() => validateSearchQuery.Invoke(null, [query!]));
        var inner = Assert.IsType<InvalidOperationException>(exception.InnerException);
        Assert.Equal("Select up to 10 fields.", inner.Message);
    }

    private static MethodInfo GetValidateSearchQueryMethod()
    {
        var providerType = typeof(OpenAuditHistoryViewerCommand).GetNestedType("DefaultAuditHistoryProvider", BindingFlags.NonPublic);
        Assert.NotNull(providerType);

        var method = providerType.GetMethod("ValidateSearchQuery", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);
        return method;
    }
}
