using DataverseTools.Core.Dataverse;
using Microsoft.Xrm.Sdk.Query;

namespace DataverseTools.Tests;

public class DataverseFastSearchTranslationTests
{
    [Fact]
    public async Task TranslateQueryAsync_AggregateQuery_ReturnsFetchXml()
    {
        var operations = new DataverseFastSearchOperations();
        var query = new FastSearchQuery(
            "opportunity",
            "o",
            false,
            true,
            [
                new FastSearchSelectedColumn("Account Name", "name", "a", FastSearchAggregateFunction.None),
                new FastSearchSelectedColumn("Total Estimated Value", "estimatedvalue", "o", FastSearchAggregateFunction.Sum)
            ],
            [
                new FastSearchGroupBy("a", "name")
            ],
            [
                new FastSearchCondition("o", "statecode", ConditionOperator.Equal, 0)
            ],
            [
                new FastSearchOrderBy("a", "name", false)
            ],
            [
                new FastSearchJoin("account", "a", "o", "parentaccountid", "a", "accountid")
            ]);

        var translated = await ((IFastSearchQueryTranslator)operations).TranslateQueryAsync(
            null!,
            query,
            1,
            20,
            null,
            CancellationToken.None);

        Assert.Contains("<fetch", translated);
        Assert.Contains("aggregate='true'", translated);
        Assert.Contains("<condition attribute='statecode' operator='eq' value='0' />", translated);
    }

    [Fact]
    public async Task TranslateQueryAsync_AggregateQuery_WithUnsupportedOperator_Throws()
    {
        var operations = new DataverseFastSearchOperations();
        var query = new FastSearchQuery(
            "account",
            null,
            false,
            true,
            [
                new FastSearchSelectedColumn("Account Count", "accountid", "account", FastSearchAggregateFunction.Count)
            ],
            [],
            [
                new FastSearchCondition("account", "statecode", ConditionOperator.In, 0)
            ],
            [],
            []);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ((IFastSearchQueryTranslator)operations).TranslateQueryAsync(
                null!,
                query,
                1,
                20,
                null,
                CancellationToken.None));
    }

    [Fact]
    public async Task TranslateQueryAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        var operations = new DataverseFastSearchOperations();
        var query = new FastSearchQuery(
            "account",
            null,
            false,
            true,
            [
                new FastSearchSelectedColumn("Account Count", "accountid", "account", FastSearchAggregateFunction.Count)
            ],
            [],
            [],
            [],
            []);

        using var cancellationSource = new CancellationTokenSource();
        cancellationSource.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            ((IFastSearchQueryTranslator)operations).TranslateQueryAsync(
                null!,
                query,
                1,
                20,
                null,
                cancellationSource.Token));
    }
}
