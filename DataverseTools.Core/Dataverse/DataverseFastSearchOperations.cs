using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System.Globalization;

namespace DataverseTools.Core.Dataverse;

public sealed class DataverseFastSearchOperations : IFastSearchOperations
{
    public Task<FastSearchPageResult> QueryPageAsync(
        ServiceClient connection,
        FastSearchQuery query,
        int pageNumber,
        int pageSize,
        string? pagingCookie,
        CancellationToken cancellationToken)
    {
        var expression = new QueryExpression(query.EntityLogicalName)
        {
            ColumnSet = query.SelectAllColumns
                ? new ColumnSet(true)
                : new ColumnSet(query.SelectedColumns.ToArray()),
            PageInfo = new PagingInfo
            {
                Count = pageSize,
                PageNumber = pageNumber,
                PagingCookie = pagingCookie,
                ReturnTotalRecordCount = true
            }
        };

        foreach (var condition in query.Conditions)
        {
            if (condition.Value is null)
            {
                expression.Criteria.AddCondition(condition.AttributeName, condition.Operator);
            }
            else
            {
                expression.Criteria.AddCondition(condition.AttributeName, condition.Operator, condition.Value);
            }
        }

        foreach (var orderBy in query.OrderBy)
        {
            expression.AddOrder(orderBy.AttributeName, orderBy.Descending ? OrderType.Descending : OrderType.Ascending);
        }

        var result = connection.RetrieveMultiple(expression);
        var rows = result.Entities
            .Select(entity => new FastSearchRow(entity.Id.ToString("D", CultureInfo.InvariantCulture), MapRowValues(entity, query)))
            .ToArray();

        int? totalRecordCount = result.TotalRecordCount >= 0 ? result.TotalRecordCount : null;
        int? totalPageCount = totalRecordCount.HasValue
            ? (int)Math.Ceiling(totalRecordCount.Value / (double)pageSize)
            : null;

        return Task.FromResult(new FastSearchPageResult(
            pageNumber,
            rows,
            result.MoreRecords,
            result.PagingCookie,
            totalRecordCount,
            totalPageCount));
    }

    private static IReadOnlyDictionary<string, string> MapRowValues(Entity entity, FastSearchQuery query)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (query.SelectAllColumns)
        {
            foreach (var attribute in entity.Attributes.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
            {
                values[attribute.Key] = FormatValue(attribute.Value);
            }

            return values;
        }

        foreach (var column in query.SelectedColumns)
        {
            values[column] = entity.Attributes.TryGetValue(column, out var attributeValue)
                ? FormatValue(attributeValue)
                : string.Empty;
        }

        return values;
    }

    private static string FormatValue(object? value)
    {
        if (value is null)
        {
            return string.Empty;
        }

        return value switch
        {
            AliasedValue aliasedValue => FormatValue(aliasedValue.Value),
            OptionSetValue optionSetValue => optionSetValue.Value.ToString(CultureInfo.InvariantCulture),
            Money money => money.Value.ToString(CultureInfo.InvariantCulture),
            EntityReference entityReference => string.IsNullOrWhiteSpace(entityReference.Name)
                ? entityReference.Id.ToString("D", CultureInfo.InvariantCulture)
                : $"{entityReference.Name} ({entityReference.Id:D})",
            DateTime dateTime => dateTime.ToUniversalTime().ToString("u", CultureInfo.InvariantCulture),
            DateTimeOffset dateTimeOffset => dateTimeOffset.ToUniversalTime().ToString("u", CultureInfo.InvariantCulture),
            bool boolValue => boolValue ? "true" : "false",
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty
        };
    }
}
