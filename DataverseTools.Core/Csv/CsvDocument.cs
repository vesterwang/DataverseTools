namespace DataverseTools.Core.Csv;

public sealed class CsvDocument
{
    public required bool HasHeader { get; init; }
    public required IReadOnlyList<string> Headers { get; init; }
    public required IReadOnlyList<DataverseTools.Core.Data.ListRow> Rows { get; init; }
}
