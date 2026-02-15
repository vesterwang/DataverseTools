namespace DataverseTools.Core.Csv;

public sealed class CsvParseOptions
{
    public char Delimiter { get; init; } = ',';
    public bool HasHeader { get; init; } = true;
}
