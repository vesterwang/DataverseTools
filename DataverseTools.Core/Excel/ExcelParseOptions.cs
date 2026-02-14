namespace DataverseTools.Core.Excel;

public sealed class ExcelParseOptions
{
    public string? SheetName { get; init; }
    public int StartRowNumber { get; init; } = 1;
    public bool HasHeader { get; init; } = true;
}
