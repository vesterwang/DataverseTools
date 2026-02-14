using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;

namespace DataverseTools.Core.Excel;

public abstract class DataverseExcelImportCommandBase : IToolCommand
{
    private readonly ExcelWorkbookParser _excelParser = new();

    public abstract string Name { get; }
    public abstract string Description { get; }
    public virtual string Category => "General";

    protected virtual string Usage => $"Usage: {Name} -Path <xlsxPath> [-SheetName <name>] [-StartRowNumber <number>] [-HasHeader <true|false>]";
    protected virtual string NoRowsMessage => "No rows found in worksheet.";

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetValue("Path", out var excelPath) || string.IsNullOrWhiteSpace(excelPath))
        {
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        if (!File.Exists(excelPath))
        {
            await context.Output.WriteLineAsync($"Excel file not found: {excelPath}");
            return 1;
        }

        arguments.TryGetValue("SheetName", out var sheetName);

        var startRowNumber = 1;
        if (arguments.TryGetValue("StartRowNumber", out var startRowValue) && !string.IsNullOrWhiteSpace(startRowValue))
        {
            if (!int.TryParse(startRowValue, out startRowNumber) || startRowNumber < 1)
            {
                await context.Output.WriteLineAsync("StartRowNumber must be an integer >= 1.");
                return 1;
            }
        }

        var hasHeader = true;
        if (arguments.TryGetValue("HasHeader", out var hasHeaderValue) && !string.IsNullOrWhiteSpace(hasHeaderValue))
        {
            if (!bool.TryParse(hasHeaderValue, out hasHeader))
            {
                await context.Output.WriteLineAsync("HasHeader must be true or false.");
                return 1;
            }
        }

        ExcelDocument excelDocument;
        try
        {
            excelDocument = _excelParser.ParseFile(excelPath, new ExcelParseOptions
            {
                SheetName = sheetName,
                StartRowNumber = startRowNumber,
                HasHeader = hasHeader
            });

            await ValidateDocumentAsync(excelDocument, context, cancellationToken);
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

        var serviceClient = await context.GetOrCreateConnectionAsync(cancellationToken);
        var importedCount = 0;
        var failedCount = 0;

        foreach (var row in excelDocument.Rows)
        {
            try
            {
                var entity = await MapRowToEntityAsync(row, excelDocument.HasHeader, serviceClient, cancellationToken);
                await ImportEntityAsync(entity, serviceClient, cancellationToken);
                importedCount++;
            }
            catch (Exception exception)
            {
                failedCount++;
                await context.Output.WriteLineAsync($"Failed to import row {row.RowNumber}: {exception.Message}");
            }
        }

        await context.Output.WriteLineAsync($"Import completed. Sheet: {excelDocument.SheetName}, Total: {excelDocument.Rows.Count}, Imported: {importedCount}, Failed: {failedCount}");
        return failedCount == 0 ? 0 : 1;
    }

    protected virtual Task ValidateDocumentAsync(ExcelDocument excelDocument, CommandContext context, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    protected abstract Task<Entity> MapRowToEntityAsync(DataverseTools.Core.Data.ListRow row, bool hasHeader, ServiceClient serviceClient, CancellationToken cancellationToken);

    protected virtual Task ImportEntityAsync(Entity entity, ServiceClient serviceClient, CancellationToken cancellationToken)
    {
        serviceClient.Create(entity);
        return Task.CompletedTask;
    }
}
