using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace DataverseTools.Core.Excel;

public sealed class ExcelWorkbookParser
{
    public ExcelDocument ParseFile(string filePath, ExcelParseOptions? options = null)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("Excel file path is required.", nameof(filePath));
        }

        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("Excel file not found.", filePath);
        }

        var parseOptions = options ?? new ExcelParseOptions();
        if (parseOptions.StartRowNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "StartRowNumber must be >= 1.");
        }

        using var spreadsheetDocument = SpreadsheetDocument.Open(filePath, false);
        var workbookPart = spreadsheetDocument.WorkbookPart
            ?? throw new InvalidOperationException("WorkbookPart is missing.");

        var sheets = workbookPart.Workbook.Sheets?.Elements<Sheet>().ToArray() ?? [];
        if (sheets.Length == 0)
        {
            throw new InvalidOperationException("Workbook does not contain any sheets.");
        }

        var targetSheet = ResolveSheet(sheets, parseOptions.SheetName);
        var worksheetPart = (WorksheetPart)workbookPart.GetPartById(targetSheet.Id!);
        var sheetData = worksheetPart.Worksheet.GetFirstChild<SheetData>();
        var sharedStringTable = workbookPart.SharedStringTablePart?.SharedStringTable;

        var rows = sheetData?.Elements<Row>()
            .Where(row => (int)(row.RowIndex?.Value ?? 0) >= parseOptions.StartRowNumber)
            .ToArray() ?? [];

        if (rows.Length == 0)
        {
            return new ExcelDocument
            {
                HasHeader = parseOptions.HasHeader,
                SheetName = targetSheet.Name?.Value ?? string.Empty,
                Headers = [],
                Rows = []
            };
        }

        var headers = parseOptions.HasHeader
            ? ExtractRowValues(rows[0], sharedStringTable)
                .Select(value => value.Trim())
                .ToArray()
            : [];

        var headerIndex = parseOptions.HasHeader
            ? BuildHeaderIndex(headers)
            : null;

        var dataRows = parseOptions.HasHeader ? rows.Skip(1) : rows.AsEnumerable();

        var listRows = dataRows
            .Select(row =>
            {
                var values = ExtractRowValues(row, sharedStringTable)
                    .Select(value => value.Trim())
                    .ToArray();

                var rowNumber = (int)(row.RowIndex?.Value ?? 0);
                return new DataverseTools.Core.Data.ListRow(rowNumber, values, headerIndex);
            })
            .ToArray();

        return new ExcelDocument
        {
            HasHeader = parseOptions.HasHeader,
            SheetName = targetSheet.Name?.Value ?? string.Empty,
            Headers = headers,
            Rows = listRows
        };
    }

    private static Sheet ResolveSheet(IReadOnlyCollection<Sheet> sheets, string? sheetName)
    {
        if (string.IsNullOrWhiteSpace(sheetName))
        {
            return sheets.First();
        }

        var selected = sheets.FirstOrDefault(sheet =>
            sheet.Name?.Value?.Equals(sheetName, StringComparison.OrdinalIgnoreCase) == true);

        return selected ?? throw new InvalidOperationException($"Sheet '{sheetName}' not found.");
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

    private static string[] ExtractRowValues(Row row, SharedStringTable? sharedStringTable)
    {
        var valuesByColumn = new Dictionary<int, string>();
        var fallbackColumnIndex = 0;

        foreach (var cell in row.Elements<Cell>())
        {
            var columnIndex = GetColumnIndex(cell.CellReference?.Value);
            if (columnIndex < 0)
            {
                columnIndex = fallbackColumnIndex;
            }

            valuesByColumn[columnIndex] = GetCellValue(cell, sharedStringTable);
            fallbackColumnIndex = columnIndex + 1;
        }

        if (valuesByColumn.Count == 0)
        {
            return [];
        }

        var maxColumnIndex = valuesByColumn.Keys.Max();
        var values = new string[maxColumnIndex + 1];
        for (var index = 0; index <= maxColumnIndex; index++)
        {
            values[index] = valuesByColumn.TryGetValue(index, out var value) ? value : string.Empty;
        }

        return values;
    }

    private static string GetCellValue(Cell cell, SharedStringTable? sharedStringTable)
    {
        var rawValue = cell.CellValue?.InnerText ?? string.Empty;

        if (cell.DataType is null)
        {
            return rawValue;
        }

        if (cell.DataType.Value == CellValues.SharedString)
        {
            return ResolveSharedString(rawValue, sharedStringTable);
        }

        if (cell.DataType.Value == CellValues.InlineString)
        {
            return cell.InlineString?.InnerText ?? string.Empty;
        }

        if (cell.DataType.Value == CellValues.Boolean)
        {
            return rawValue == "1" ? "true" : "false";
        }

        return rawValue;
    }

    private static string ResolveSharedString(string value, SharedStringTable? sharedStringTable)
    {
        if (sharedStringTable is null)
        {
            return value;
        }

        if (!int.TryParse(value, out var sharedStringIndex))
        {
            return value;
        }

        var item = sharedStringTable.Elements<SharedStringItem>().ElementAtOrDefault(sharedStringIndex);
        if (item is null)
        {
            return value;
        }

        if (item.Text is not null)
        {
            return item.Text.Text ?? string.Empty;
        }

        return string.Concat(item.Elements<Run>().Select(run => run.Text?.Text ?? string.Empty));
    }

    private static int GetColumnIndex(string? cellReference)
    {
        if (string.IsNullOrWhiteSpace(cellReference))
        {
            return -1;
        }

        var letters = new string(cellReference
            .TakeWhile(character => char.IsLetter(character))
            .ToArray());

        if (letters.Length == 0)
        {
            return -1;
        }

        var index = 0;
        foreach (var letter in letters)
        {
            index = (index * 26) + (char.ToUpperInvariant(letter) - 'A' + 1);
        }

        return index - 1;
    }
}
