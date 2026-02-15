using System.Globalization;

namespace DataverseTools.Core.Runtime;

public static class CommandArgumentExtensions
{
    public static bool TryGetValue<T>(this IReadOnlyDictionary<string, string> arguments, string key, out T value)
    {
        value = default!;

        if (!arguments.TryGetValue(key, out var rawValue) || string.IsNullOrWhiteSpace(rawValue))
        {
            return false;
        }

        if (!TryConvert(rawValue, typeof(T), out var converted))
        {
            return false;
        }

        value = (T)converted!;
        return true;
    }

    public static bool TryGetValue<T>(this IReadOnlyDictionary<string, string> arguments, out T value, params string[] keys)
    {
        value = default!;

        foreach (var key in keys)
        {
            if (arguments.TryGetValue<T>(key, out value))
            {
                return true;
            }
        }

        return false;
    }

    public static bool TryConvert(string rawValue, Type targetType, out object? value)
    {
        value = null;
        var underlyingType = Nullable.GetUnderlyingType(targetType) ?? targetType;
        var trimmed = rawValue.Trim();

        if (underlyingType == typeof(string))
        {
            value = trimmed;
            return true;
        }

        if (underlyingType == typeof(bool))
        {
            if (trimmed.Equals("true", StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals("1", StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals("yes", StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals("on", StringComparison.OrdinalIgnoreCase))
            {
                value = true;
                return true;
            }

            if (trimmed.Equals("false", StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals("0", StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals("no", StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals("off", StringComparison.OrdinalIgnoreCase))
            {
                value = false;
                return true;
            }

            return false;
        }

        if (underlyingType == typeof(char))
        {
            if (trimmed.Length != 1)
            {
                return false;
            }

            value = trimmed[0];
            return true;
        }

        if (underlyingType == typeof(Guid))
        {
            if (!Guid.TryParse(trimmed, out var guid))
            {
                return false;
            }

            value = guid;
            return true;
        }

        if (underlyingType.IsEnum)
        {
            if (!Enum.TryParse(underlyingType, trimmed, true, out var enumValue))
            {
                return false;
            }

            value = enumValue;
            return true;
        }

        try
        {
            var converted = Convert.ChangeType(trimmed, underlyingType, CultureInfo.InvariantCulture);
            if (converted is null)
            {
                return false;
            }

            value = converted;
            return true;
        }
        catch
        {
            return false;
        }
    }
}