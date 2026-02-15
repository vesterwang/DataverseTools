namespace DataverseTools.Core.Excel;

public sealed class ExcelDocument
{
    public required bool HasHeader { get; init; }
    public required string SheetName { get; init; }
    public required IReadOnlyList<string> Headers { get; init; }
    public required IReadOnlyList<DataverseTools.Core.Data.ListRow> Rows { get; init; }
}
