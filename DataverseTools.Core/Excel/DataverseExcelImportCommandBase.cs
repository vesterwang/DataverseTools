using DataverseTools.Core.Import;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;

namespace DataverseTools.Core.Excel;

public abstract class DataverseExcelImportCommandBase : DataverseEntityImportCommandBase, IToolCommand
{
    private readonly ExcelWorkbookParser _excelParser = new();

    public virtual string Usage => $"Usage: {Name} -Path <xlsx Path> -SheetName <name> [-StartRowNumber <number>, default: 1] [-HasHeader <true|false>, default: true] {BatchOptionsUsage}";
    protected virtual string NoRowsMessage => "No rows found in worksheet.";

    [CommandArgument("Path", Required = true)]
    [CommandArgument("SheetName", Required = true)]
    [CommandArgument("StartRowNumber", ValueType = typeof(int), Min = 1)]
    [CommandArgument("HasHeader", ValueType = typeof(bool))]
    [CommandArgument("BatchSize", ValueType = typeof(int), Min = 1, Max = 1000)]
    [CommandArgument("NoBatch", ValueType = typeof(bool))]
    public virtual Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        return ExecuteImportAsync(context, arguments, cancellationToken);
    }

    protected async Task<int> ExecuteImportAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        InitializeCommandContext(context);
        arguments.TryGetValue<string>(out var excelPath, "Path");

        if (!File.Exists(excelPath))
        {
            await context.Output.WriteLineAsync($"Excel file not found: {excelPath}");
            return 1;
        }

        arguments.TryGetValue<string>(out var sheetName, "SheetName");

        var startRowNumber = arguments.TryGetValue<int>(out var parsedStartRowNumber, "StartRowNumber")
            ? parsedStartRowNumber
            : 1;

        var hasHeader = !arguments.TryGetValue<bool>(out var parsedHasHeader, "HasHeader") || parsedHasHeader;

        ExcelDocument excelDocument;
        try
        {
            excelDocument = _excelParser.ParseFile(excelPath, new ExcelParseOptions
            {
                SheetName = sheetName,
                StartRowNumber = startRowNumber,
                HasHeader = hasHeader
            });

            await ValidateDocumentAsync(excelDocument, cancellationToken);
        }
        catch (Exception exception)
        {
            await context.Output.WriteLineAsync($"Excel parsing failed: {exception.Message}");
            return 1;
        }

        if (excelDocument.Rows.Count == 0)
        {
            await context.Output.WriteLineAsync(NoRowsMessage);
            return 0;
        }

        return await ImportRowsAsync(
            context,
            arguments,
            excelDocument.Rows,
            excelDocument.HasHeader,
            summary => $"Import completed. Sheet: {excelDocument.SheetName}, Total: {summary.Total}, Imported: {summary.Imported}, Skipped: {summary.Skipped}, Failed: {summary.Failed}",
            cancellationToken);
    }

    protected virtual Task ValidateDocumentAsync(ExcelDocument excelDocument, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    protected override Task<Entity> MapRowToEntityAsync(DataverseTools.Core.Data.ListRow row, bool hasHeader, ServiceClient serviceClient, CancellationToken cancellationToken)
    {
        return base.MapRowToEntityAsync(row, hasHeader, serviceClient, cancellationToken);
    }
}
