using Microsoft.Xrm.Sdk.Query;

namespace DataverseTools.Core.Dataverse;

public sealed record FastSearchQuery(
    string EntityLogicalName,
    string? BaseAlias,
    bool SelectAllColumns,
    bool IsAggregateQuery,
    IReadOnlyList<FastSearchSelectedColumn> SelectedColumns,
    IReadOnlyList<FastSearchGroupBy> GroupBy,
    IReadOnlyList<FastSearchCondition> Conditions,
    IReadOnlyList<FastSearchOrderBy> OrderBy,
    IReadOnlyList<FastSearchJoin> Joins);

public sealed record FastSearchSelectedColumn(
    string OutputName,
    string AttributeName,
    string? SourceEntity,
    FastSearchAggregateFunction AggregateFunction);

public enum FastSearchAggregateFunction
{
    None = 0,
    Count = 1,
    Sum = 2,
    Avg = 3,
    Min = 4,
    Max = 5
}

public sealed record FastSearchGroupBy(
    string? SourceEntity,
    string AttributeName);

public sealed record FastSearchJoin(
    string EntityLogicalName,
    string Alias,
    string FromEntity,
    string FromAttribute,
    string ToEntity,
    string ToAttribute);

public sealed record FastSearchCondition(
    string? EntityName,
    string AttributeName,
    ConditionOperator Operator,
    object? Value);

public sealed record FastSearchOrderBy(
    string? EntityName,
    string AttributeName,
    bool Descending);

public sealed record FastSearchRow(string RecordId, IReadOnlyDictionary<string, string> Values);

public sealed record FastSearchPageResult(
    int PageNumber,
    IReadOnlyList<FastSearchRow> Rows,
    bool MoreRecords,
    string? NextPagingCookie,
    int? TotalRecordCount,
    int? TotalPageCount);
