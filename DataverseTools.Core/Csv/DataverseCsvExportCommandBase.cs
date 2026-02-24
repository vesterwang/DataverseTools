using DataverseTools.Core.Runtime;
using Microsoft.Xrm.Sdk;
using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;

namespace DataverseTools.Core.Csv;

public abstract class DataverseCsvExportCommandBase : IToolCommand
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> PropertyCache = new();

    public abstract string Name { get; }
    public abstract string Description { get; }

    public virtual string Usage => $"Usage: {Name} -Path <csvPath> [-Delimiter <char>] [-Append <bool>]";
    protected virtual string NoRowsMessage => "No rows returned from query.";

    [CommandArgument("Path", Required = true)]
    [CommandArgument("Delimiter", ValueType = typeof(char))]
    [CommandArgument("Append", ValueType = typeof(bool))]
    public virtual Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        return ExecuteExportAsync(context, arguments, cancellationToken);
    }

    protected virtual async Task<int> ExecuteExportAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetValue<string>(out var outputPath, "Path")
            || string.IsNullOrWhiteSpace(outputPath))
        {
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        var delimiter = arguments.TryGetValue<char>(out var parsedDelimiter, "Delimiter")
            ? parsedDelimiter
            : ',';

        var append = arguments.TryGetValue<bool>(out var parsedAppend, "Append")
            ? parsedAppend
            : false;

        var outputDirectory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(outputDirectory))
        {
            Directory.CreateDirectory(outputDirectory);
        }

        IReadOnlyList<object?> rows;
        try
        {
            rows = await GetRowsAsync(context, arguments, cancellationToken);
        }
        catch (Exception exception)
        {
            await context.Output.WriteLineAsync($"Query execution failed: {exception.Message}");
            return 1;
        }

        try
        {
            await WriteCsvAsync(outputPath, rows, delimiter, append, cancellationToken);
        }
        catch (Exception exception)
        {
            await context.Output.WriteLineAsync($"CSV export failed: {exception.Message}");
            return 1;
        }

        if (rows.Count == 0)
        {
            await context.Output.WriteLineAsync(NoRowsMessage);
        }

        await context.Output.WriteLineAsync($"Export completed. Rows: {rows.Count}, Path: {outputPath}");
        return 0;
    }

    protected abstract Task<IReadOnlyList<object?>> GetRowsAsync(
        CommandContext context,
        IReadOnlyDictionary<string, string> arguments,
        CancellationToken cancellationToken);

    protected virtual async Task WriteCsvAsync(string outputPath, IReadOnlyList<object?> rows, char delimiter, bool append, CancellationToken cancellationToken)
    {
        var columnsByRow = rows.Select(ConvertRowToColumns).ToArray();
        var headers = GetHeaders(columnsByRow);

        var fileExists = File.Exists(outputPath);
        var fileMode = append && fileExists ? FileMode.Append : FileMode.Create;

        await using var stream = new FileStream(outputPath, fileMode, FileAccess.Write);
        await using var writer = new StreamWriter(stream);

        // Write headers only if creating a new file or appending to an empty file
        if (fileMode == FileMode.Create)
        {
            if (headers.Count == 0)
            {
                return;
            }

            await writer.WriteLineAsync(string.Join(delimiter, headers.Select(header => EscapeCsv(header, delimiter))));
        }

        foreach (var columns in columnsByRow)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var values = headers.Select(header =>
            {
                var value = columns.TryGetValue(header, out var attributeValue)
                    ? FormatCsvValue(attributeValue)
                    : string.Empty;

                return EscapeCsv(value, delimiter);
            });

            await writer.WriteLineAsync(string.Join(delimiter, values));
        }
    }

    protected virtual IReadOnlyList<string> GetHeaders(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows)
    {
        var headers = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            foreach (var key in row.Keys)
            {
                if (seen.Add(key))
                {
                    headers.Add(key);
                }
            }
        }

        return headers;
    }

    private static IReadOnlyDictionary<string, object?> ConvertRowToColumns(object? row)
    {
        if (row is null)
        {
            return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        }

        if (row is Entity entity)
        {
            return entity.Attributes.ToDictionary(pair => pair.Key, pair => (object?)pair.Value, StringComparer.OrdinalIgnoreCase);
        }

        if (row is IReadOnlyDictionary<string, object?> readOnlyDictionary)
        {
            return readOnlyDictionary;
        }

        if (row is IDictionary<string, object?> dictionary)
        {
            return new Dictionary<string, object?>(dictionary, StringComparer.OrdinalIgnoreCase);
        }

        if (row is IDictionary nonGenericDictionary)
        {
            var converted = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (DictionaryEntry item in nonGenericDictionary)
            {
                if (item.Key is string key)
                {
                    converted[key] = item.Value;
                }
            }

            return converted;
        }

        var rowType = row.GetType();
        if (rowType.IsPrimitive
            || rowType == typeof(string)
            || rowType == typeof(decimal)
            || rowType == typeof(DateTime)
            || rowType == typeof(DateTimeOffset)
            || rowType == typeof(Guid))
        {
            return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["Value"] = row
            };
        }

        var properties = PropertyCache.GetOrAdd(rowType, static type =>
            type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(property => property.CanRead && property.GetIndexParameters().Length == 0)
                .ToArray());

        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in properties)
        {
            result[property.Name] = property.GetValue(row);
        }

        return result;
    }

    private static string EscapeCsv(string value, char delimiter)
    {
        if (value.IndexOfAny(['\r', '\n', '"', delimiter]) >= 0)
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }

        return value;
    }

    private static string FormatCsvValue(object? value)
    {
        return value switch
        {
            null => string.Empty,
            AliasedValue aliasedValue => FormatCsvValue(aliasedValue.Value),
            OptionSetValue optionSetValue => optionSetValue.Value.ToString(CultureInfo.InvariantCulture),
            OptionSetValueCollection optionSetValues => string.Join('|', optionSetValues.Select(item => item.Value.ToString(CultureInfo.InvariantCulture))),
            EntityReference entityReference when !string.IsNullOrWhiteSpace(entityReference.Name) => entityReference.Name,
            EntityReference entityReference => entityReference.Id.ToString(),
            Money money => money.Value.ToString(CultureInfo.InvariantCulture),
            DateTime dateTime => dateTime.ToString("o", CultureInfo.InvariantCulture),
            bool boolean => boolean ? "true" : "false",
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty
        };
    }
}