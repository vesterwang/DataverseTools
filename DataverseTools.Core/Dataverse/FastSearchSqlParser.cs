using Microsoft.Xrm.Sdk.Query;
using System.Globalization;
using System.Text.RegularExpressions;

namespace DataverseTools.Core.Dataverse;

public static class FastSearchSqlParser
{
    private static readonly Regex SelectFirstQueryRegex = new(
        @"^\s*SELECT\s+(?<select>.+?)\s+FROM\s+(?<from>.+?)(?:\s+WHERE\s+(?<where>.+?))?(?:\s+ORDER\s+BY\s+(?<order>.+?))?\s*;?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex FromFirstQueryRegex = new(
        @"^\s*FROM\s+(?<from>.+?)\s+SELECT\s+(?<select>.+?)(?:\s+WHERE\s+(?<where>.+?))?(?:\s+ORDER\s+BY\s+(?<order>.+?))?\s*;?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex JoinRegex = new(
        @"\s+INNER\s+JOIN\s+(?<entity>[A-Za-z0-9_]+)(?:\s+(?:AS\s+)?(?<alias>[A-Za-z0-9_]+))?\s+ON\s+(?<left>[A-Za-z0-9_]+\.[A-Za-z0-9_]+)\s*=\s*(?<right>[A-Za-z0-9_]+\.[A-Za-z0-9_]+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ConditionRegex = new(
        @"^(?<field>[A-Za-z0-9_\.]+)\s*(?<op>!=|<>|>=|<=|=|>|<|LIKE)\s*(?<value>.+)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex SelectColumnRegex = new(
        @"^(?<field>[A-Za-z0-9_\.]+)(?:\s+(?:AS\s+)?(?<alias>""[^""]+""|'[^']+'|[A-Za-z0-9_]+))?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool TryParse(string? sql, out FastSearchQuery? query, out string? error)
    {
        query = null;
        error = null;

        if (string.IsNullOrWhiteSpace(sql))
        {
            error = "Query is required.";
            return false;
        }

        var match = TryMatchQuery(sql.Trim());
        if (!match.Success)
        {
            error = "Invalid SQL-style query. Expected either: SELECT <columns> FROM <table> [WHERE ...] [ORDER BY ...] OR FROM <table> SELECT <columns> [WHERE ...] [ORDER BY ...]";
            return false;
        }

        var selectClause = match.Groups["select"].Value.Trim();
        var fromClause = match.Groups["from"].Value.Trim();
        var whereClause = match.Groups["where"].Success ? match.Groups["where"].Value.Trim() : null;
        var orderClause = match.Groups["order"].Success ? match.Groups["order"].Value.Trim() : null;

        if (!TryParseFromClause(fromClause, out var entityLogicalName, out var baseAlias, out var joins, out var knownSources, out error))
        {
            return false;
        }

        var selectedColumns = ParseColumns(selectClause, knownSources, out var selectAllColumns, out error);
        if (error is not null)
        {
            return false;
        }

        var conditions = ParseConditions(whereClause, knownSources, out error);
        if (error is not null)
        {
            return false;
        }

        var orderBy = ParseOrderBy(orderClause, knownSources, out error);
        if (error is not null)
        {
            return false;
        }

        query = new FastSearchQuery(entityLogicalName, baseAlias, selectAllColumns, selectedColumns, conditions, orderBy, joins);
        return true;
    }

    private static Match TryMatchQuery(string sql)
    {
        var selectFirst = SelectFirstQueryRegex.Match(sql);
        if (selectFirst.Success)
        {
            return selectFirst;
        }

        return FromFirstQueryRegex.Match(sql);
    }

    private static bool TryParseFromClause(
        string fromClause,
        out string baseEntity,
        out string? baseAlias,
        out IReadOnlyList<FastSearchJoin> joins,
        out HashSet<string> knownSources,
        out string? error)
    {
        baseEntity = string.Empty;
        baseAlias = null;
        joins = [];
        knownSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        error = null;

        if (string.IsNullOrWhiteSpace(fromClause))
        {
            error = "FROM clause is required.";
            return false;
        }

        var trimmedFromClause = fromClause.Trim();
        var baseMatch = Regex.Match(
            trimmedFromClause,
            @"^(?<entity>[A-Za-z0-9_]+)(?<rest>.*)$",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);

        if (!baseMatch.Success)
        {
            error = "Invalid FROM clause.";
            return false;
        }

        var candidateBase = baseMatch.Groups["entity"].Value;
        if (!IsValidIdentifier(candidateBase))
        {
            error = $"Invalid table name in FROM clause: '{candidateBase}'.";
            return false;
        }

        baseEntity = candidateBase;
        knownSources.Add(baseEntity);

        var rest = baseMatch.Groups["rest"].Value;
        var aliasMatch = Regex.Match(rest, @"^\s+(?:AS\s+)?(?<alias>[A-Za-z0-9_]+)(?<tail>.*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (aliasMatch.Success)
        {
            var candidateAlias = aliasMatch.Groups["alias"].Value;
            if (!string.Equals(candidateAlias, "INNER", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(candidateAlias, "WHERE", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(candidateAlias, "ORDER", StringComparison.OrdinalIgnoreCase)
                && IsValidIdentifier(candidateAlias))
            {
                baseAlias = candidateAlias;
                knownSources.Add(baseAlias);
                rest = aliasMatch.Groups["tail"].Value;
            }
        }

        if (string.IsNullOrWhiteSpace(rest))
        {
            return true;
        }

        var parsedJoins = new List<FastSearchJoin>();
        var matches = JoinRegex.Matches(rest);
        if (matches.Count == 0)
        {
            error = "Invalid JOIN syntax. Expected: INNER JOIN <table> [AS alias] ON <left.tablefield> = <right.tablefield>.";
            return false;
        }

        var consumedTo = 0;
        foreach (Match match in matches)
        {
            var gap = rest[consumedTo..match.Index];
            if (!string.IsNullOrWhiteSpace(gap))
            {
                error = $"Invalid JOIN segment near '{gap.Trim()}'.";
                return false;
            }

            var joinEntity = match.Groups["entity"].Value.Trim();
            var joinAlias = match.Groups["alias"].Success && !string.IsNullOrWhiteSpace(match.Groups["alias"].Value)
                ? match.Groups["alias"].Value.Trim()
                : joinEntity;

            if (!IsValidIdentifier(joinEntity) || !IsValidIdentifier(joinAlias))
            {
                error = "JOIN table or alias contains invalid characters.";
                return false;
            }

            if (!TryParseQualifiedReference(match.Groups["left"].Value.Trim(), out var leftSource, out var leftAttribute)
                || !TryParseQualifiedReference(match.Groups["right"].Value.Trim(), out var rightSource, out var rightAttribute))
            {
                error = "JOIN ON clause must reference fields as <table>.<field>.";
                return false;
            }

            var leftIsJoin = string.Equals(leftSource, joinAlias, StringComparison.OrdinalIgnoreCase)
                || string.Equals(leftSource, joinEntity, StringComparison.OrdinalIgnoreCase);
            var rightIsJoin = string.Equals(rightSource, joinAlias, StringComparison.OrdinalIgnoreCase)
                || string.Equals(rightSource, joinEntity, StringComparison.OrdinalIgnoreCase);

            if (leftIsJoin == rightIsJoin)
            {
                error = "JOIN ON must relate one joined table field to one existing table field.";
                return false;
            }

            var fromSource = leftIsJoin ? rightSource : leftSource;
            var fromAttribute = leftIsJoin ? rightAttribute : leftAttribute;
            var toAttribute = leftIsJoin ? leftAttribute : rightAttribute;

            if (!string.IsNullOrWhiteSpace(baseAlias)
                && string.Equals(fromSource, baseAlias, StringComparison.OrdinalIgnoreCase))
            {
                fromSource = baseEntity;
            }

            if (!knownSources.Contains(fromSource))
            {
                error = $"JOIN source '{fromSource}' must be the FROM table or a previously defined join alias.";
                return false;
            }

            parsedJoins.Add(new FastSearchJoin(joinEntity, joinAlias, fromSource, fromAttribute, joinEntity, toAttribute));
            knownSources.Add(joinEntity);
            knownSources.Add(joinAlias);

            consumedTo = match.Index + match.Length;
        }

        var tail = rest[consumedTo..];
        if (!string.IsNullOrWhiteSpace(tail))
        {
            error = $"Invalid JOIN tail near '{tail.Trim()}'.";
            return false;
        }

        joins = parsedJoins;
        return true;
    }

    private static IReadOnlyList<FastSearchSelectedColumn> ParseColumns(
        string selectClause,
        ISet<string> knownSources,
        out bool selectAllColumns,
        out string? error)
    {
        error = null;
        selectAllColumns = false;

        if (string.Equals(selectClause, "*", StringComparison.Ordinal))
        {
            selectAllColumns = true;
            return [];
        }

        var columnTokens = selectClause
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(column => !string.IsNullOrWhiteSpace(column))
            .ToArray();

        if (columnTokens.Length == 0)
        {
            error = "SELECT clause must include at least one column or '*'";
            return [];
        }

        var columns = new List<FastSearchSelectedColumn>(columnTokens.Length);
        foreach (var token in columnTokens)
        {
            if (!TryParseSelectColumn(token, knownSources, out var sourceEntity, out var attributeName, out var outputName))
            {
                error = $"SELECT clause contains invalid column '{token}'.";
                return [];
            }

            columns.Add(new FastSearchSelectedColumn(outputName, attributeName, sourceEntity));
        }

        return columns;
    }

    private static IReadOnlyList<FastSearchCondition> ParseConditions(string? whereClause, ISet<string> knownSources, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(whereClause))
        {
            return [];
        }

        var tokens = Regex.Split(whereClause, "\\s+AND\\s+", RegexOptions.IgnoreCase)
            .Where(token => !string.IsNullOrWhiteSpace(token))
            .ToArray();

        var result = new List<FastSearchCondition>();
        foreach (var token in tokens)
        {
            var match = ConditionRegex.Match(token.Trim());
            if (!match.Success)
            {
                error = $"Invalid WHERE condition: '{token.Trim()}'";
                return [];
            }

            var field = match.Groups["field"].Value.Trim();
            var opText = match.Groups["op"].Value.Trim().ToUpperInvariant();
            var rawValue = match.Groups["value"].Value.Trim();

            if (!TryParseFieldReference(field, knownSources, out var entityName, out var attributeName))
            {
                error = $"Invalid attribute name in WHERE clause: '{field}'.";
                return [];
            }

            if (!TryMapOperator(opText, out var conditionOperator))
            {
                error = $"Unsupported operator '{opText}' in WHERE clause.";
                return [];
            }

            if (!TryParseValue(rawValue, out var value, out var valueError))
            {
                error = valueError;
                return [];
            }

            if (value is null)
            {
                if (conditionOperator == ConditionOperator.Equal)
                {
                    conditionOperator = ConditionOperator.Null;
                }
                else if (conditionOperator == ConditionOperator.NotEqual)
                {
                    conditionOperator = ConditionOperator.NotNull;
                }
                else
                {
                    error = "NULL is only supported with '=' and '!=' operators.";
                    return [];
                }
            }

            result.Add(new FastSearchCondition(entityName, attributeName, conditionOperator, value));
        }

        return result;
    }

    private static IReadOnlyList<FastSearchOrderBy> ParseOrderBy(string? orderClause, ISet<string> knownSources, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(orderClause))
        {
            return [];
        }

        var tokens = orderClause
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(token => !string.IsNullOrWhiteSpace(token))
            .ToArray();

        var result = new List<FastSearchOrderBy>();
        foreach (var token in tokens)
        {
            var parts = token.Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length is 0 or > 2)
            {
                error = $"Invalid ORDER BY segment: '{token}'.";
                return [];
            }

            var field = parts[0];
            if (!TryParseFieldReference(field, knownSources, out var entityName, out var attributeName))
            {
                error = $"Invalid ORDER BY attribute name: '{field}'.";
                return [];
            }

            var descending = false;
            if (parts.Length == 2)
            {
                var direction = parts[1].ToUpperInvariant();
                if (direction == "DESC")
                {
                    descending = true;
                }
                else if (direction != "ASC")
                {
                    error = $"Invalid ORDER BY direction '{parts[1]}'. Use ASC or DESC.";
                    return [];
                }
            }

            result.Add(new FastSearchOrderBy(entityName, attributeName, descending));
        }

        return result;
    }

    private static bool TryParseFieldReference(string token, ISet<string> knownSources, out string? sourceEntity, out string attributeName)
    {
        sourceEntity = null;
        attributeName = string.Empty;

        if (!token.Contains('.'))
        {
            if (!IsValidIdentifier(token))
            {
                return false;
            }

            attributeName = token;
            return true;
        }

        if (!TryParseQualifiedReference(token, out var candidateSource, out var candidateAttribute))
        {
            return false;
        }

        if (!knownSources.Contains(candidateSource))
        {
            return false;
        }

        sourceEntity = candidateSource;
        attributeName = candidateAttribute;
        return true;
    }

    private static bool TryParseSelectColumn(
        string token,
        ISet<string> knownSources,
        out string? sourceEntity,
        out string attributeName,
        out string outputName)
    {
        sourceEntity = null;
        attributeName = string.Empty;
        outputName = string.Empty;

        var match = SelectColumnRegex.Match(token.Trim());
        if (!match.Success)
        {
            return false;
        }

        var fieldToken = match.Groups["field"].Value.Trim();
        if (!TryParseFieldReference(fieldToken, knownSources, out sourceEntity, out attributeName))
        {
            return false;
        }

        outputName = fieldToken;
        if (match.Groups["alias"].Success)
        {
            var alias = match.Groups["alias"].Value.Trim();
            if (IsSingleQuoted(alias) || IsDoubleQuoted(alias))
            {
                alias = alias[1..^1];
            }

            if (string.IsNullOrWhiteSpace(alias))
            {
                return false;
            }

            outputName = alias;
        }

        return true;
    }

    private static bool TryParseQualifiedReference(string token, out string source, out string attribute)
    {
        source = string.Empty;
        attribute = string.Empty;

        var parts = token.Split('.', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2)
        {
            return false;
        }

        if (!IsValidIdentifier(parts[0]) || !IsValidIdentifier(parts[1]))
        {
            return false;
        }

        source = parts[0];
        attribute = parts[1];
        return true;
    }

    private static bool TryMapOperator(string text, out ConditionOperator conditionOperator)
    {
        switch (text)
        {
            case "=":
                conditionOperator = ConditionOperator.Equal;
                return true;
            case "!=":
            case "<>":
                conditionOperator = ConditionOperator.NotEqual;
                return true;
            case ">":
                conditionOperator = ConditionOperator.GreaterThan;
                return true;
            case ">=":
                conditionOperator = ConditionOperator.GreaterEqual;
                return true;
            case "<":
                conditionOperator = ConditionOperator.LessThan;
                return true;
            case "<=":
                conditionOperator = ConditionOperator.LessEqual;
                return true;
            case "LIKE":
                conditionOperator = ConditionOperator.Like;
                return true;
            default:
                conditionOperator = default;
                return false;
        }
    }

    private static bool TryParseValue(string rawValue, out object? value, out string? error)
    {
        value = null;
        error = null;

        if (string.Equals(rawValue, "NULL", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (IsSingleQuoted(rawValue) || IsDoubleQuoted(rawValue))
        {
            value = rawValue[1..^1].Replace("''", "'", StringComparison.Ordinal);
            return true;
        }

        if (bool.TryParse(rawValue, out var boolValue))
        {
            value = boolValue;
            return true;
        }

        if (int.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var intValue))
        {
            value = intValue;
            return true;
        }

        if (decimal.TryParse(rawValue, NumberStyles.Number, CultureInfo.InvariantCulture, out var decimalValue))
        {
            value = decimalValue;
            return true;
        }

        if (Guid.TryParse(rawValue, out var guidValue))
        {
            value = guidValue;
            return true;
        }

        if (DateTime.TryParse(rawValue, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var dateTimeValue))
        {
            value = dateTimeValue;
            return true;
        }

        if (!rawValue.Contains(' '))
        {
            value = rawValue;
            return true;
        }

        error = $"Unable to parse WHERE value '{rawValue}'. Quote string values containing spaces.";
        return false;
    }

    private static bool IsSingleQuoted(string value)
    {
        return value.Length >= 2 && value[0] == '\'' && value[^1] == '\'';
    }

    private static bool IsDoubleQuoted(string value)
    {
        return value.Length >= 2 && value[0] == '"' && value[^1] == '"';
    }

    private static bool IsValidIdentifier(string text)
    {
        return Regex.IsMatch(text, "^[A-Za-z0-9_]+$", RegexOptions.CultureInvariant);
    }
}
