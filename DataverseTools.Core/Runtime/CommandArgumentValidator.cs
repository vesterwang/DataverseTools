using System.Reflection;

namespace DataverseTools.Core.Runtime;

public static class CommandArgumentValidator
{
    public static bool TryValidate(IToolCommand command, IReadOnlyDictionary<string, string> arguments, out string? error)
        => TryValidate(command, arguments, implicitArguments: null, out error);

    internal static bool TryValidate(
        IToolCommand command,
        IReadOnlyDictionary<string, string> arguments,
        IReadOnlySet<string>? implicitArguments,
        out string? error)
    {
        error = null;

        var executeMethod = command.GetType().GetMethod(nameof(IToolCommand.ExecuteAsync), BindingFlags.Instance | BindingFlags.Public);
        if (executeMethod is null)
        {
            return true;
        }

        var rules = executeMethod.GetCustomAttributes<CommandArgumentAttribute>(inherit: true).ToArray();
        if (rules.Length == 0)
        {
            return true;
        }

        foreach (var rule in rules)
        {
            var keys = new[] { rule.Name }.Concat(rule.Aliases ?? []).ToArray();
            var hasValue = TryGetRawValue(arguments, keys, out var rawValue, out var matchedKey);
            if (rule.RequiresExplicitValue && (hasValue
                ? implicitArguments?.Contains(matchedKey) == true
                : keys.Any(arguments.ContainsKey)))
            {
                error = $"Argument '-{matchedKey}' requires a value.\n{command.Usage}";
                return false;
            }

            if (!hasValue)
            {
                if (rule.Required)
                {
                    error = command.Usage;
                    return false;
                }

                continue;
            }

            if (!CommandArgumentExtensions.TryConvert(rawValue!, rule.ValueType, out var convertedValue))
            {
                error = $"Argument '-{matchedKey}' must be {rule.ValueType.Name}.\n{command.Usage}";
                return false;
            }

            if (rule.AllowedValues.Length > 0)
            {
                var stringValue = Convert.ToString(convertedValue)?.Trim();
                if (string.IsNullOrWhiteSpace(stringValue)
                    || !rule.AllowedValues.Any(value => value.Equals(stringValue, StringComparison.OrdinalIgnoreCase)))
                {
                    error = $"Argument '-{matchedKey}' must be one of: {string.Join(", ", rule.AllowedValues)}.\n{command.Usage}";
                    return false;
                }
            }

            if (!double.IsNaN(rule.Min) || !double.IsNaN(rule.Max))
            {
                if (!TryConvertToDouble(convertedValue, out var numericValue))
                {
                    error = $"Argument '-{matchedKey}' does not support range validation.\n{command.Usage}";
                    return false;
                }

                if (!double.IsNaN(rule.Min) && numericValue < rule.Min)
                {
                    error = $"Argument '-{matchedKey}' must be >= {rule.Min}.\n{command.Usage}";
                    return false;
                }

                if (!double.IsNaN(rule.Max) && numericValue > rule.Max)
                {
                    error = $"Argument '-{matchedKey}' must be <= {rule.Max}.\n{command.Usage}";
                    return false;
                }
            }
        }

        return true;
    }

    private static bool TryGetRawValue(IReadOnlyDictionary<string, string> arguments, IReadOnlyList<string> keys, out string? rawValue, out string matchedKey)
    {
        foreach (var key in keys)
        {
            if (!arguments.TryGetValue(key, out var value))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            rawValue = value;
            matchedKey = key;
            return true;
        }

        rawValue = null;
        matchedKey = keys[0];
        return false;
    }

    private static bool TryConvertToDouble(object? value, out double numericValue)
    {
        numericValue = 0;
        if (value is null)
        {
            return false;
        }

        try
        {
            numericValue = Convert.ToDouble(value);
            return true;
        }
        catch
        {
            return false;
        }
    }
}