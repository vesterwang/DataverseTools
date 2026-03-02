using Microsoft.Crm.Sdk.Messages;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System.Security;
using System.Globalization;
using System.Text.RegularExpressions;

namespace DataverseTools.Core.Dataverse;

public sealed class DataverseFastSearchOperations : IFastSearchOperations, IFastSearchQueryTranslator
{
    public Task<FastSearchPageResult> QueryPageAsync(
        ServiceClient connection,
        FastSearchQuery query,
        int pageNumber,
        int pageSize,
        string? pagingCookie,
        CancellationToken cancellationToken)
    {
        if (query.IsAggregateQuery)
        {
            return QueryAggregatePageAsync(connection, query, pageNumber, pageSize, pagingCookie);
        }
        var executionPlan = BuildNonAggregateExecutionPlan(query, pageNumber, pageSize, pagingCookie);
        var expression = executionPlan.Expression;
        var sourceToAlias = executionPlan.SourceToAlias;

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

    public Task<string> TranslateQueryAsync(
        ServiceClient connection,
        FastSearchQuery query,
        int pageNumber,
        int pageSize,
        string? pagingCookie,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (query.IsAggregateQuery)
        {
            var aggregateAliasByOutput = BuildAggregateAliasByOutput(query.SelectedColumns);
            var aggregateFetchXml = BuildAggregateFetchXml(query, pageNumber, pageSize, pagingCookie, aggregateAliasByOutput);
            return Task.FromResult(aggregateFetchXml);
        }

        var executionPlan = BuildNonAggregateExecutionPlan(query, pageNumber, pageSize, pagingCookie);
        var response = (QueryExpressionToFetchXmlResponse)connection.Execute(new QueryExpressionToFetchXmlRequest
        {
            Query = executionPlan.Expression
        });

        return Task.FromResult(response.FetchXml ?? string.Empty);
    }

    private static NonAggregateExecutionPlan BuildNonAggregateExecutionPlan(
        FastSearchQuery query,
        int pageNumber,
        int pageSize,
        string? pagingCookie)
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
            .Where(column => column.AggregateFunction == FastSearchAggregateFunction.None)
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
                .Where(column => column.AggregateFunction == FastSearchAggregateFunction.None)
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

        return new NonAggregateExecutionPlan(expression, sourceToAlias);
    }

    private static Task<FastSearchPageResult> QueryAggregatePageAsync(
        ServiceClient connection,
        FastSearchQuery query,
        int pageNumber,
        int pageSize,
        string? pagingCookie)
    {
        var aggregateAliasByOutput = BuildAggregateAliasByOutput(query.SelectedColumns);
        var fetchXml = BuildAggregateFetchXml(query, pageNumber, pageSize, pagingCookie, aggregateAliasByOutput);
        var result = connection.RetrieveMultiple(new FetchExpression(fetchXml));

        var rows = result.Entities
            .Select(entity => new FastSearchRow(Guid.Empty.ToString("D", CultureInfo.InvariantCulture), MapAggregateRowValues(entity, query.SelectedColumns, aggregateAliasByOutput)))
            .ToArray();

        return Task.FromResult(new FastSearchPageResult(
            pageNumber,
            rows,
            result.MoreRecords,
            result.PagingCookie,
            null,
            null));
    }

    private static string BuildAggregateFetchXml(
        FastSearchQuery query,
        int pageNumber,
        int pageSize,
        string? pagingCookie,
        IReadOnlyDictionary<string, string> aggregateAliasByOutput)
    {
        var fetchAttributes = $"page='{pageNumber}' count='{pageSize}' aggregate='true'";
        if (!string.IsNullOrWhiteSpace(pagingCookie))
        {
            fetchAttributes = $"{fetchAttributes} paging-cookie='{EscapeXmlAttribute(pagingCookie)}'";
        }

        var linkBySource = new Dictionary<string, FastSearchJoin>(StringComparer.OrdinalIgnoreCase);
        foreach (var join in query.Joins)
        {
            linkBySource[join.Alias] = join;
            linkBySource[join.EntityLogicalName] = join;
        }

        var groupedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var groupBy in query.GroupBy)
        {
            groupedSet.Add(BuildSourceAttributeKey(groupBy.SourceEntity, groupBy.AttributeName));
        }

        var rootConditions = query.Conditions
            .Where(condition => string.IsNullOrWhiteSpace(condition.EntityName)
                || string.Equals(condition.EntityName, query.EntityLogicalName, StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrWhiteSpace(query.BaseAlias) && string.Equals(condition.EntityName, query.BaseAlias, StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        var linkConditions = query.Conditions
            .Where(condition => !rootConditions.Contains(condition))
            .GroupBy(condition => condition.EntityName!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.OrdinalIgnoreCase);

        var orderedBySource = query.OrderBy
            .GroupBy(order => order.EntityName ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.OrdinalIgnoreCase);

        var rootSourceKeys = BuildRootSourceKeys(query);
        var rootAttributes = query.SelectedColumns
            .Where(column => BelongsToRoot(column.SourceEntity, rootSourceKeys))
            .Select(column => BuildAggregateAttributeXml(column, groupedSet, query.EntityLogicalName, aggregateAliasByOutput[column.OutputName]))
            .ToArray();

        var rootOrders = query.OrderBy
            .Where(order => string.IsNullOrWhiteSpace(order.EntityName)
                || string.Equals(order.EntityName, query.EntityLogicalName, StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrWhiteSpace(query.BaseAlias) && string.Equals(order.EntityName, query.BaseAlias, StringComparison.OrdinalIgnoreCase)))
            .Select(BuildOrderXml)
            .ToArray();

        var linkXml = BuildLinkEntitiesXml(query, query.EntityLogicalName, linkBySource, groupedSet, linkConditions, orderedBySource, aggregateAliasByOutput);

        return $"<fetch {fetchAttributes}><entity name='{EscapeXmlAttribute(query.EntityLogicalName)}'>{string.Concat(rootAttributes)}{BuildFilterXml(rootConditions)}{string.Concat(rootOrders)}{linkXml}</entity></fetch>";
    }

    private static string BuildLinkEntitiesXml(
        FastSearchQuery query,
        string fromSource,
        IReadOnlyDictionary<string, FastSearchJoin> joinsBySource,
        ISet<string> groupedSet,
        IReadOnlyDictionary<string, FastSearchCondition[]> linkConditions,
        IReadOnlyDictionary<string, FastSearchOrderBy[]> orderedBySource,
        IReadOnlyDictionary<string, string> aggregateAliasByOutput)
    {
        var children = query.Joins
            .Where(join => string.Equals(join.FromEntity, fromSource, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (children.Length == 0)
        {
            return string.Empty;
        }

        var parts = new List<string>();
        foreach (var join in children)
        {
            var sourceKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                join.Alias,
                join.EntityLogicalName
            };

            var selectedColumns = query.SelectedColumns
                .Where(column => !string.IsNullOrWhiteSpace(column.SourceEntity) && sourceKeys.Contains(column.SourceEntity!))
                .Select(column => BuildAggregateAttributeXml(column, groupedSet, query.EntityLogicalName, aggregateAliasByOutput[column.OutputName]))
                .ToArray();

            var conditions = linkConditions.TryGetValue(join.Alias, out var aliasConditions)
                ? aliasConditions
                : (linkConditions.TryGetValue(join.EntityLogicalName, out var entityConditions) ? entityConditions : []);

            var orders = orderedBySource.TryGetValue(join.Alias, out var aliasOrders)
                ? aliasOrders
                : (orderedBySource.TryGetValue(join.EntityLogicalName, out var entityOrders) ? entityOrders : []);

            var nested = BuildLinkEntitiesXml(query, join.Alias, joinsBySource, groupedSet, linkConditions, orderedBySource, aggregateAliasByOutput);

            parts.Add($"<link-entity name='{EscapeXmlAttribute(join.EntityLogicalName)}' from='{EscapeXmlAttribute(join.ToAttribute)}' to='{EscapeXmlAttribute(join.FromAttribute)}' alias='{EscapeXmlAttribute(join.Alias)}' link-type='inner'>{string.Concat(selectedColumns)}{BuildFilterXml(conditions)}{string.Concat(orders.Select(BuildOrderXml))}{nested}</link-entity>");
        }

        return string.Concat(parts);
    }

    private static string BuildAggregateAttributeXml(
        FastSearchSelectedColumn column,
        ISet<string> groupedSet,
        string baseEntityLogicalName,
        string aggregateAlias)
    {
        var name = column.AttributeName == "*"
            ? $"{baseEntityLogicalName}id"
            : column.AttributeName;
        var alias = EscapeXmlAttribute(aggregateAlias);
        var escapedName = EscapeXmlAttribute(name);

        if (column.AggregateFunction == FastSearchAggregateFunction.None)
        {
            var key = BuildSourceAttributeKey(column.SourceEntity, column.AttributeName);
            if (!groupedSet.Contains(key))
            {
                return string.Empty;
            }

            return $"<attribute name='{escapedName}' alias='{alias}' groupby='true' />";
        }

        var aggregateName = column.AggregateFunction.ToString().ToLowerInvariant();
        return $"<attribute name='{escapedName}' alias='{alias}' aggregate='{aggregateName}' />";
    }

    private static string BuildFilterXml(IEnumerable<FastSearchCondition> conditions)
    {
        var tokens = conditions.ToArray();
        if (tokens.Length == 0)
        {
            return string.Empty;
        }

        var filters = tokens.Select(BuildConditionXml);
        return $"<filter type='and'>{string.Concat(filters)}</filter>";
    }

    private static string BuildConditionXml(FastSearchCondition condition)
    {
        var op = MapFetchOperator(condition.Operator);
        var attr = EscapeXmlAttribute(condition.AttributeName);
        if (condition.Value is null)
        {
            return $"<condition attribute='{attr}' operator='{op}' />";
        }

        var value = EscapeXmlAttribute(FormatConditionValue(condition.Value));
        return $"<condition attribute='{attr}' operator='{op}' value='{value}' />";
    }

    private static string BuildOrderXml(FastSearchOrderBy order)
    {
        var attribute = EscapeXmlAttribute(order.AttributeName);
        var descending = order.Descending ? "true" : "false";
        return $"<order attribute='{attribute}' descending='{descending}' />";
    }

    private static string MapFetchOperator(ConditionOperator conditionOperator)
    {
        return conditionOperator switch
        {
            ConditionOperator.Equal => "eq",
            ConditionOperator.NotEqual => "ne",
            ConditionOperator.GreaterThan => "gt",
            ConditionOperator.GreaterEqual => "ge",
            ConditionOperator.LessThan => "lt",
            ConditionOperator.LessEqual => "le",
            ConditionOperator.Like => "like",
            ConditionOperator.Null => "null",
            ConditionOperator.NotNull => "not-null",
            _ => throw new InvalidOperationException($"Unsupported operator '{conditionOperator}' for aggregate query.")
        };
    }

    private static string FormatConditionValue(object value)
    {
        return value switch
        {
            DateTime dateTime => dateTime.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture),
            Guid guid => guid.ToString("D", CultureInfo.InvariantCulture),
            bool boolValue => boolValue ? "1" : "0",
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty
        };
    }

    private static IReadOnlyDictionary<string, string> MapAggregateRowValues(
        Entity entity,
        IReadOnlyList<FastSearchSelectedColumn> selectedColumns,
        IReadOnlyDictionary<string, string> aggregateAliasByOutput)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in selectedColumns)
        {
            var aggregateAlias = aggregateAliasByOutput[column.OutputName];
            values[column.OutputName] = entity.Attributes.TryGetValue(aggregateAlias, out var attributeValue)
                ? ResolveDisplayValue(entity, aggregateAlias, attributeValue)
                : string.Empty;
        }

        return values;
    }

    private static HashSet<string> BuildRootSourceKeys(FastSearchQuery query)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            query.EntityLogicalName
        };

        if (!string.IsNullOrWhiteSpace(query.BaseAlias))
        {
            keys.Add(query.BaseAlias);
        }

        return keys;
    }

    private static bool BelongsToRoot(string? sourceEntity, ISet<string> rootSources)
    {
        if (string.IsNullOrWhiteSpace(sourceEntity))
        {
            return true;
        }

        return rootSources.Contains(sourceEntity);
    }

    private static string BuildSourceAttributeKey(string? sourceEntity, string attributeName)
    {
        return $"{sourceEntity ?? string.Empty}.{attributeName}";
    }

    private static string EscapeXmlAttribute(string value)
    {
        return SecurityElement.Escape(value) ?? string.Empty;
    }

    private static Dictionary<string, string> BuildAggregateAliasByOutput(IReadOnlyList<FastSearchSelectedColumn> selectedColumns)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var column in selectedColumns)
        {
            var alias = BuildSafeFetchAlias(column.OutputName);
            var candidate = alias;
            var suffix = 2;
            while (!used.Add(candidate))
            {
                candidate = $"{alias}_{suffix}";
                suffix++;
            }

            result[column.OutputName] = candidate;
        }

        return result;
    }

    private static string BuildSafeFetchAlias(string outputName)
    {
        if (string.IsNullOrWhiteSpace(outputName))
        {
            return "col";
        }

        var chars = outputName.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            var character = chars[i];
            var isValid = (character >= 'A' && character <= 'Z')
                || (character >= 'a' && character <= 'z')
                || (character >= '0' && character <= '9')
                || character == '_';
            chars[i] = isValid ? character : '_';
        }

        var normalized = new string(chars).Trim('_');
        if (string.IsNullOrWhiteSpace(normalized))
        {
            normalized = "col";
        }

        var first = normalized[0];
        var firstValid = (first >= 'A' && first <= 'Z')
            || (first >= 'a' && first <= 'z')
            || first == '_';

        if (!firstValid)
        {
            normalized = $"c_{normalized}";
        }

        return normalized;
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
                values[attribute.Key] = ResolveDisplayValue(entity, attribute.Key, attribute.Value);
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
                ? ResolveDisplayValue(entity, attributeKey, attributeValue)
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
                : $"{entityReference.Name} | {entityReference.Id:D}",
            DateTime dateTime => dateTime.ToUniversalTime().ToString("u", CultureInfo.InvariantCulture),
            DateTimeOffset dateTimeOffset => dateTimeOffset.ToUniversalTime().ToString("u", CultureInfo.InvariantCulture),
            bool boolValue => boolValue ? "true" : "false",
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty
        };
    }

    private static string GetRawValue(object? attributeValue)
    {
        if (attributeValue is null)
        {
            return string.Empty;
        }

        return attributeValue switch
        {
            AliasedValue aliasedValue => GetRawValue(aliasedValue.Value),
            OptionSetValue optionSetValue => optionSetValue.Value.ToString(CultureInfo.InvariantCulture),
            EntityReference entityReference => entityReference.Id.ToString("D", CultureInfo.InvariantCulture),
            _ => string.Empty
        };
    }

    private static string ResolveDisplayValue(Entity entity, string attributeKey, object? attributeValue)
    {
        var hasFormattedValue = entity.FormattedValues.TryGetValue(attributeKey, out var formattedValue)
            && !string.IsNullOrWhiteSpace(formattedValue);

        if (!hasFormattedValue)
        {
            return FormatValue(attributeValue);
        }

        // For values that have both a raw value (ID) and display name, combine them
        var rawValue = GetRawValue(attributeValue);
        if (!string.IsNullOrEmpty(rawValue) && !string.Equals(rawValue, formattedValue, StringComparison.OrdinalIgnoreCase))
        {
            if (TrySplitDisplayNameAndGuid(formattedValue!, out var displayName, out var displayGuid)
                && string.Equals(displayGuid, rawValue, StringComparison.OrdinalIgnoreCase))
            {
                return $"{displayName} | {rawValue}";
            }

            return $"{formattedValue} | {rawValue}";
        }

        if (TrySplitDisplayNameAndGuid(formattedValue!, out var normalizedDisplayName, out var normalizedGuid))
        {
            return $"{normalizedDisplayName} | {normalizedGuid}";
        }

        return formattedValue;
    }

    private static bool TrySplitDisplayNameAndGuid(string value, out string displayName, out string guid)
    {
        displayName = string.Empty;
        guid = string.Empty;

        var trimmed = value.Trim();
        var match = Regex.Match(trimmed, @"^(?<name>.+?)\s*\((?<guid>[0-9a-fA-F\-]{36})\)$", RegexOptions.CultureInvariant);
        if (!match.Success)
        {
            return false;
        }

        if (!Guid.TryParse(match.Groups["guid"].Value, out var parsedGuid))
        {
            return false;
        }

        var parsedName = match.Groups["name"].Value.Trim();
        if (string.IsNullOrWhiteSpace(parsedName))
        {
            return false;
        }

        displayName = parsedName;
        guid = parsedGuid.ToString("D", CultureInfo.InvariantCulture);
        return true;
    }

    private sealed record NonAggregateExecutionPlan(
        QueryExpression Expression,
        IReadOnlyDictionary<string, string> SourceToAlias);
}
