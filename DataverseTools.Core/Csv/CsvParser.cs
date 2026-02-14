namespace DataverseTools.Core.Csv;

public sealed class CsvParser
{
    public CsvDocument ParseFile(string filePath, CsvParseOptions? options = null)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("CSV file path is required.", nameof(filePath));
        }

        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("CSV file not found.", filePath);
        }

        var parseOptions = options ?? new CsvParseOptions();

        var lines = File.ReadAllLines(filePath)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .ToArray();

        if (lines.Length == 0)
        {
            return new CsvDocument
            {
                HasHeader = parseOptions.HasHeader,
                Headers = [],
                Rows = []
            };
        }

        var dataStartIndex = 0;
        string[] headers;
        IReadOnlyDictionary<string, int>? headerIndex = null;

        if (parseOptions.HasHeader)
        {
            headers = CsvLineParser.ParseLine(lines[0], parseOptions.Delimiter)
                .Select(value => value.Trim())
                .ToArray();
            headerIndex = BuildHeaderIndex(headers);
            dataStartIndex = 1;
        }
        else
        {
            headers = [];
        }

        var rows = new List<DataverseTools.Core.Data.ListRow>();
        for (var index = dataStartIndex; index < lines.Length; index++)
        {
            var values = CsvLineParser.ParseLine(lines[index], parseOptions.Delimiter)
                .Select(value => value.Trim())
                .ToArray();
            rows.Add(new DataverseTools.Core.Data.ListRow(index + 1, values, headerIndex));
        }

        return new CsvDocument
        {
            HasHeader = parseOptions.HasHeader,
            Headers = headers,
            Rows = rows
        };
    }

    private static IReadOnlyDictionary<string, int> BuildHeaderIndex(IReadOnlyList<string> headers)
    {
        var headerIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < headers.Count; index++)
        {
            if (string.IsNullOrWhiteSpace(headers[index]))
            {
                continue;
            }

            headerIndex[headers[index].Trim()] = index;
        }

        return headerIndex;
    }
}
