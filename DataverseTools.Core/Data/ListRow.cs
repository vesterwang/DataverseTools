using System.Globalization;
using Microsoft.Xrm.Sdk;

namespace DataverseTools.Core.Data;

public class ListRow
{
    private readonly IReadOnlyDictionary<string, int>? _headerIndex;
    private readonly IReadOnlyList<string> _values;

    internal ListRow(int rowNumber, IReadOnlyList<string> values, IReadOnlyDictionary<string, int>? headerIndex)
    {
        RowNumber = rowNumber;
        _values = values;
        _headerIndex = headerIndex;
    }

    public int RowNumber { get; }

    public IReadOnlyList<string> Values => _values;

    public string? Get(int index)
    {
        if (index < 0 || index >= _values.Count)
        {
            return null;
        }

        return _values[index].Trim();
    }

    public T? Get<T>(int index)
    {
        var rawValue = Get(index);
        return ConvertValue<T>(rawValue);
    }

    public string? Get(string headerName)
    {
        if (_headerIndex is null)
        {
            throw new InvalidOperationException("List data does not include headers. Use index-based accessors or parse with HasHeader=true.");
        }

        if (string.IsNullOrWhiteSpace(headerName))
        {
            throw new ArgumentException("Header name is required.", nameof(headerName));
        }

        if (!_headerIndex.TryGetValue(headerName.Trim(), out var index))
        {
            return null;
        }

        return Get(index);
    }

    public T? Get<T>(string headerName)
    {
        var rawValue = Get(headerName);
        return ConvertValue<T>(rawValue);
    }

    private static T? ConvertValue<T>(string? rawValue)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
        {
            return default;
        }

        var targetType = typeof(T);
        var underlyingType = Nullable.GetUnderlyingType(targetType) ?? targetType;

        if (underlyingType == typeof(Money))
        {
            var decimalValue = decimal.Parse(rawValue, CultureInfo.InvariantCulture);
            return (T?)(object)new Money(decimalValue);
        }

        if (underlyingType == typeof(OptionSetValue))
        {
            var optionValue = int.Parse(rawValue, CultureInfo.InvariantCulture);
            return (T?)(object)new OptionSetValue(optionValue);
        }

        if (underlyingType == typeof(EntityReference))
        {
            return (T?)(object)ParseEntityReference(rawValue);
        }

        if (underlyingType == typeof(Guid))
        {
            var guidValue = Guid.Parse(rawValue);
            return (T?)(object)guidValue;
        }

        object converted;
        if (underlyingType.IsEnum)
        {
            converted = Enum.Parse(underlyingType, rawValue, ignoreCase: true);
        }
        else
        {
            converted = Convert.ChangeType(rawValue, underlyingType, CultureInfo.InvariantCulture);
        }

        return (T?)converted;
    }

    private static EntityReference ParseEntityReference(string rawValue)
    {
        var separators = new[] { '|', ':' };
        foreach (var separator in separators)
        {
            var parts = rawValue.Split(separator, 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(parts[0]))
            {
                continue;
            }

            if (!Guid.TryParse(parts[1], out var id))
            {
                continue;
            }

            return new EntityReference(parts[0], id);
        }

        throw new FormatException("EntityReference must be in '<logicalName>|<guid>' or '<logicalName>:<guid>' format.");
    }
}
