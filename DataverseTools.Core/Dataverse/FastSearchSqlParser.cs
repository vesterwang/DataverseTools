using Microsoft.Xrm.Sdk.Query;
using System.Globalization;
using System.Text.RegularExpressions;

namespace DataverseTools.Core.Dataverse;

public static class FastSearchSqlParser
{
    private static readonly Regex SelectFirstQueryRegex = new(
        @"^\s*SELECT\s+(?<select>.+?)\s+FROM\s+(?<entity>[A-Za-z0-9_]+)(?:\s+WHERE\s+(?<where>.+?))?(?:\s+ORDER\s+BY\s+(?<order>.+?))?\s*;?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex FromFirstQueryRegex = new(
        @"^\s*FROM\s+(?<entity>[A-Za-z0-9_]+)\s+SELECT\s+(?<select>.+?)(?:\s+WHERE\s+(?<where>.+?))?(?:\s+ORDER\s+BY\s+(?<order>.+?))?\s*;?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex ConditionRegex = new(
        @"^(?<field>[A-Za-z0-9_]+)\s*(?<op>!=|<>|>=|<=|=|>|<|LIKE)\s*(?<value>.+)$",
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
        var entityLogicalName = match.Groups["entity"].Value.Trim();
        var whereClause = match.Groups["where"].Success ? match.Groups["where"].Value.Trim() : null;
        var orderClause = match.Groups["order"].Success ? match.Groups["order"].Value.Trim() : null;

        var selectedColumns = ParseColumns(selectClause, out var selectAllColumns, out error);
        if (error is not null)
        {
            return false;
        }

        var conditions = ParseConditions(whereClause, out error);
        if (error is not null)
        {
            return false;
        }

        var orderBy = ParseOrderBy(orderClause, out error);
        if (error is not null)
        {
            return false;
        }

        query = new FastSearchQuery(entityLogicalName, selectAllColumns, selectedColumns, conditions, orderBy);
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

    private static IReadOnlyList<string> ParseColumns(string selectClause, out bool selectAllColumns, out string? error)
    {
        error = null;
        selectAllColumns = false;

        if (string.Equals(selectClause, "*", StringComparison.Ordinal))
        {
            selectAllColumns = true;
            return [];
        }

        var columns = selectClause
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(column => !string.IsNullOrWhiteSpace(column))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (columns.Length == 0)
        {
            error = "SELECT clause must include at least one column or '*'";
            return [];
        }

        if (columns.Any(column => !IsValidIdentifier(column)))
        {
            error = "SELECT clause contains invalid column name(s).";
            return [];
        }

        return columns;
    }

    private static IReadOnlyList<FastSearchCondition> ParseConditions(string? whereClause, out string? error)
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

            if (!IsValidIdentifier(field))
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

            result.Add(new FastSearchCondition(field, conditionOperator, value));
        }

        return result;
    }

    private static IReadOnlyList<FastSearchOrderBy> ParseOrderBy(string? orderClause, out string? error)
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
            if (!IsValidIdentifier(field))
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

            result.Add(new FastSearchOrderBy(field, descending));
        }

        return result;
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
