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
        var sourceToAlias = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [query.EntityLogicalName] = query.EntityLogicalName
        };
        if (!string.IsNullOrWhiteSpace(query.BaseAlias))
        {
            sourceToAlias[query.BaseAlias] = query.EntityLogicalName;
        }
        var linksByAlias = new Dictionary<string, LinkEntity>(StringComparer.OrdinalIgnoreCase);

        var baseSelectedColumns = query.SelectedColumns
            .Where(column => string.IsNullOrWhiteSpace(column.SourceEntity)
                || string.Equals(column.SourceEntity, query.EntityLogicalName, StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrWhiteSpace(query.BaseAlias) && string.Equals(column.SourceEntity, query.BaseAlias, StringComparison.OrdinalIgnoreCase)))
            .Select(column => column.AttributeName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var expression = new QueryExpression(query.EntityLogicalName)
        {
            ColumnSet = query.SelectAllColumns
                ? new ColumnSet(true)
                : new ColumnSet(baseSelectedColumns),
            PageInfo = new PagingInfo
            {
                Count = pageSize,
                PageNumber = pageNumber,
                PagingCookie = pagingCookie,
                ReturnTotalRecordCount = true
            }
        };

        foreach (var join in query.Joins)
        {
            LinkEntity link;
            if (!sourceToAlias.TryGetValue(join.FromEntity, out var normalizedFromSource))
            {
                throw new InvalidOperationException($"Unknown JOIN source '{join.FromEntity}'.");
            }

            if (string.Equals(normalizedFromSource, query.EntityLogicalName, StringComparison.OrdinalIgnoreCase))
            {
                link = expression.AddLink(join.EntityLogicalName, join.FromAttribute, join.ToAttribute, JoinOperator.Inner);
            }
            else
            {
                if (!linksByAlias.TryGetValue(normalizedFromSource, out var parentLink))
                {
                    throw new InvalidOperationException($"Unknown JOIN source '{join.FromEntity}'.");
                }

                link = parentLink.AddLink(join.EntityLogicalName, join.FromAttribute, join.ToAttribute, JoinOperator.Inner);
            }

            link.EntityAlias = join.Alias;
            linksByAlias[join.Alias] = link;
            sourceToAlias[join.Alias] = join.Alias;
            sourceToAlias[join.EntityLogicalName] = join.Alias;

            if (query.SelectAllColumns)
            {
                link.Columns = new ColumnSet(true);
                continue;
            }

            var linkColumns = query.SelectedColumns
                .Where(column => string.Equals(column.SourceEntity, join.Alias, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(column.SourceEntity, join.EntityLogicalName, StringComparison.OrdinalIgnoreCase))
                .Select(column => column.AttributeName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            link.Columns = linkColumns.Length == 0
                ? new ColumnSet(false)
                : new ColumnSet(linkColumns);
        }

        foreach (var condition in query.Conditions)
        {
            if (!string.IsNullOrWhiteSpace(condition.EntityName)
                && !string.Equals(condition.EntityName, query.EntityLogicalName, StringComparison.OrdinalIgnoreCase)
                && (string.IsNullOrWhiteSpace(query.BaseAlias) || !string.Equals(condition.EntityName, query.BaseAlias, StringComparison.OrdinalIgnoreCase)))
            {
                var link = FindLinkEntity(expression, sourceToAlias, condition.EntityName);
                AddCondition(link.LinkCriteria, condition.AttributeName, condition.Operator, condition.Value);
                continue;
            }

            AddCondition(expression.Criteria, condition.AttributeName, condition.Operator, condition.Value);
        }

        foreach (var orderBy in query.OrderBy)
        {
            if (!string.IsNullOrWhiteSpace(orderBy.EntityName)
                && !string.Equals(orderBy.EntityName, query.EntityLogicalName, StringComparison.OrdinalIgnoreCase)
                && (string.IsNullOrWhiteSpace(query.BaseAlias) || !string.Equals(orderBy.EntityName, query.BaseAlias, StringComparison.OrdinalIgnoreCase)))
            {
                if (!sourceToAlias.TryGetValue(orderBy.EntityName, out var alias))
                {
                    throw new InvalidOperationException($"Unknown ORDER BY source '{orderBy.EntityName}'.");
                }

                expression.Orders.Add(new OrderExpression(orderBy.AttributeName, orderBy.Descending ? OrderType.Descending : OrderType.Ascending)
                {
                    EntityName = alias
                });
                continue;
            }

            expression.AddOrder(orderBy.AttributeName, orderBy.Descending ? OrderType.Descending : OrderType.Ascending);
        }

        var result = connection.RetrieveMultiple(expression);
        var rows = result.Entities
            .Select(entity => new FastSearchRow(entity.Id.ToString("D", CultureInfo.InvariantCulture), MapRowValues(entity, query, sourceToAlias)))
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

    private static LinkEntity FindLinkEntity(QueryExpression expression, IReadOnlyDictionary<string, string> sourceToAlias, string source)
    {
        if (!sourceToAlias.TryGetValue(source, out var alias))
        {
            throw new InvalidOperationException($"Unknown source '{source}'.");
        }

        var link = FindLinkEntityRecursive(expression.LinkEntities, alias);
        if (link is null)
        {
            throw new InvalidOperationException($"Unknown joined source '{source}'.");
        }

        return link;
    }

    private static LinkEntity? FindLinkEntityRecursive(IEnumerable<LinkEntity> links, string alias)
    {
        foreach (var link in links)
        {
            if (string.Equals(link.EntityAlias, alias, StringComparison.OrdinalIgnoreCase))
            {
                return link;
            }

            var nested = FindLinkEntityRecursive(link.LinkEntities, alias);
            if (nested is not null)
            {
                return nested;
            }
        }

        return null;
    }

    private static void AddCondition(FilterExpression criteria, string attributeName, ConditionOperator conditionOperator, object? value)
    {
        if (value is null)
        {
            criteria.AddCondition(attributeName, conditionOperator);
            return;
        }

        criteria.AddCondition(attributeName, conditionOperator, value);
    }

    private static IReadOnlyDictionary<string, string> MapRowValues(Entity entity, FastSearchQuery query, IReadOnlyDictionary<string, string> sourceToAlias)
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
            var attributeKey = column.AttributeName;
            if (!string.IsNullOrWhiteSpace(column.SourceEntity)
                && !string.Equals(column.SourceEntity, query.EntityLogicalName, StringComparison.OrdinalIgnoreCase)
                && (string.IsNullOrWhiteSpace(query.BaseAlias) || !string.Equals(column.SourceEntity, query.BaseAlias, StringComparison.OrdinalIgnoreCase)))
            {
                if (!sourceToAlias.TryGetValue(column.SourceEntity, out var alias))
                {
                    values[column.OutputName] = string.Empty;
                    continue;
                }

                attributeKey = $"{alias}.{column.AttributeName}";
            }

            values[column.OutputName] = entity.Attributes.TryGetValue(attributeKey, out var attributeValue)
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
