using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;

namespace DataverseTools.Core.Csv;

public abstract class DataverseCsvImportCommandBase : IToolCommand
{
    private readonly CsvParser _csvParser = new();

    public abstract string Name { get; }
    public abstract string Description { get; }
    public virtual string Category => "General";

    protected virtual string Usage => $"Usage: {Name} -Path <csvPath> [-Delimiter <char>] [-HasHeader <true|false>]";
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

        var serviceClient = await context.GetOrCreateConnectionAsync(cancellationToken);
        var importedCount = 0;
        var failedCount = 0;

        foreach (var row in csvDocument.Rows)
        {
            try
            {
                var entity = await MapRowToEntityAsync(row, csvDocument.HasHeader, serviceClient, cancellationToken);
                await ImportEntityAsync(entity, serviceClient, cancellationToken);
                importedCount++;
            }
            catch (Exception exception)
            {
                failedCount++;
                await context.Output.WriteLineAsync($"Failed to import row {row.RowNumber}: {exception.Message}");
            }
        }

        await context.Output.WriteLineAsync($"Import completed. Total: {csvDocument.Rows.Count}, Imported: {importedCount}, Failed: {failedCount}");
        return failedCount == 0 ? 0 : 1;
    }

    protected virtual Task ValidateDocumentAsync(CsvDocument csvDocument, CommandContext context, CancellationToken cancellationToken)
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
