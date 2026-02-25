using Microsoft.Xrm.Sdk.Query;

namespace DataverseTools.Core.Dataverse;

public sealed record FastSearchQuery(
    string EntityLogicalName,
    bool SelectAllColumns,
    IReadOnlyList<string> SelectedColumns,
    IReadOnlyList<FastSearchCondition> Conditions,
    IReadOnlyList<FastSearchOrderBy> OrderBy);

public sealed record FastSearchCondition(
    string AttributeName,
    ConditionOperator Operator,
    object? Value);

public sealed record FastSearchOrderBy(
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
