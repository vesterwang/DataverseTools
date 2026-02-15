using DataverseTools.Core.Import;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;

namespace DataverseTools.Core.Csv;

public abstract class DataverseCsvImportCommandBase : DataverseEntityImportCommandBase, IToolCommand
{
    private readonly CsvParser _csvParser = new();

    protected virtual string Usage => $"Usage: {Name} -Path <csvPath> [-Delimiter <char>] [-HasHeader <true|false>] {BatchOptionsUsage}";
    protected virtual string NoRowsMessage => "No CSV rows found.";

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetValue("Path", out var csvPath) || string.IsNullOrWhiteSpace(csvPath))
        {
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        if (!File.Exists(csvPath))
        {
            await context.Output.WriteLineAsync($"CSV file not found: {csvPath}");
            return 1;
        }

        var delimiter = ',';
        if (arguments.TryGetValue("Delimiter", out var delimiterValue) && !string.IsNullOrWhiteSpace(delimiterValue))
        {
            if (delimiterValue.Length != 1)
            {
                await context.Output.WriteLineAsync("Delimiter must be a single character.");
                return 1;
            }

            delimiter = delimiterValue[0];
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

        CsvDocument csvDocument;
        try
        {
            csvDocument = _csvParser.ParseFile(csvPath, new CsvParseOptions
            {
                Delimiter = delimiter,
                HasHeader = hasHeader
            });

            await ValidateDocumentAsync(csvDocument, context, cancellationToken);
        }
        catch (Exception exception)
        {
            await context.Output.WriteLineAsync($"CSV parsing failed: {exception.Message}");
            return 1;
        }

        if (csvDocument.Rows.Count == 0)
        {
            await context.Output.WriteLineAsync(NoRowsMessage);
            return 0;
        }

        return await ImportRowsAsync(
            context,
            arguments,
            csvDocument.Rows,
            csvDocument.HasHeader,
            summary => $"Import completed. Total: {summary.Total}, Imported: {summary.Imported}, Failed: {summary.Failed}",
            cancellationToken);
    }

    protected virtual Task ValidateDocumentAsync(CsvDocument csvDocument, CommandContext context, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    protected abstract override Task<Entity> MapRowToEntityAsync(DataverseTools.Core.Data.ListRow row, bool hasHeader, ServiceClient serviceClient, CancellationToken cancellationToken);
}
