using DataverseTools.Core.Import;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;

namespace DataverseTools.Core.Csv;

public abstract class DataverseCsvImportCommandBase : DataverseEntityImportCommandBase, IToolCommand
{
    private readonly CsvParser _csvParser = new();

    public virtual string Usage => $"Usage: {Name} -Path <csvPath> [-Delimiter <char>] [-HasHeader <true|false>] {BatchOptionsUsage}";
    protected virtual string NoRowsMessage => "No CSV rows found.";

    [CommandArgument("Path", Required = true)]
    [CommandArgument("Delimiter", ValueType = typeof(char))]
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
        arguments.TryGetValue<string>(out var csvPath, "Path");

        if (!File.Exists(csvPath))
        {
            await context.Output.WriteLineAsync($"CSV file not found: {csvPath}");
            return 1;
        }

        var delimiter = arguments.TryGetValue<char>(out var parsedDelimiter, "Delimiter")
            ? parsedDelimiter
            : ',';

        var hasHeader = !arguments.TryGetValue<bool>(out var parsedHasHeader, "HasHeader") || parsedHasHeader;

        CsvDocument csvDocument;
        try
        {
            csvDocument = _csvParser.ParseFile(csvPath, new CsvParseOptions
            {
                Delimiter = delimiter,
                HasHeader = hasHeader
            });

            await ValidateDocumentAsync(csvDocument, cancellationToken);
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
            summary => $"Import completed. Total: {summary.Total}, Imported: {summary.Imported}, Skipped: {summary.Skipped}, Failed: {summary.Failed}",
            cancellationToken);
    }

    protected virtual Task ValidateDocumentAsync(CsvDocument csvDocument, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    protected override Task<Entity> MapRowToEntityAsync(DataverseTools.Core.Data.ListRow row, bool hasHeader, ServiceClient serviceClient, CancellationToken cancellationToken)
    {
        return base.MapRowToEntityAsync(row, hasHeader, serviceClient, cancellationToken);
    }
}
