using DataverseTools.Core.Data;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using System.Reflection;

namespace DataverseTools.Core.Import;

public abstract class DataverseEntityImportCommandBase
{
    private CommandContext? commandContext;

    public abstract string Name { get; }
    public abstract string Description { get; }

    protected virtual int DefaultBatchSize => 100;
    protected virtual int MaxBatchSize => 1000;
    protected virtual string BatchOptionsUsage => "[-BatchSize <1-1000>, default: 100] [-NoBatch]";

    public virtual bool SuppressProgressIndicator => false;
    public virtual bool RequiresActiveEnvironment => true;
    protected CommandContext CommandContext => commandContext ?? throw new InvalidOperationException("CommandContext is not initialized.");

    protected void InitializeCommandContext(CommandContext context)
    {
        commandContext = context;
    }

    protected async Task<int> ImportRowsAsync(
        CommandContext context,
        IReadOnlyDictionary<string, string> arguments,
        IReadOnlyList<ListRow> rows,
        bool hasHeader,
        Func<ImportExecutionSummary, string> completionMessageFactory,
        CancellationToken cancellationToken)
    {
        InitializeCommandContext(context);
        var serviceClient = await context.GetOrCreateConnectionAsync(cancellationToken);

        var useBatch = ShouldUseBatch(arguments);
        var batchSize = arguments.TryGetValue<int>(out var parsedBatchSize, "BatchSize")
            ? parsedBatchSize
            : DefaultBatchSize;

        var importMethodOverridden = IsOverridden(nameof(ImportEntityAsync));
        var importRowMethodOverridden = IsOverridden(nameof(ImportRowAsync));
        var buildRequestMethodOverridden = IsOverridden(nameof(BuildImportRequest));
        var buildRequestAsyncMethodOverridden = IsOverridden(nameof(BuildImportRequestAsync));
        if (useBatch && (importMethodOverridden || importRowMethodOverridden) && !buildRequestMethodOverridden && !buildRequestAsyncMethodOverridden)
        {
            useBatch = false;
            await context.Output.WriteLineAsync("Batch import skipped: ImportEntityAsync/ImportRowAsync is overridden. Override BuildImportRequest or BuildImportRequestAsync to enable batch mode.");
        }

        var importedCount = 0;
        var skippedCount = 0;
        var failedCount = 0;

        if (!useBatch)
        {
            foreach (var row in rows)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    if (importRowMethodOverridden)
                    {
                        await ImportRowAsync(row, hasHeader, serviceClient, cancellationToken);
                        importedCount++;
                    }
                    else if (importMethodOverridden && !buildRequestMethodOverridden && !buildRequestAsyncMethodOverridden)
                    {
                        var entity = await MapRowToEntityAsync(row, hasHeader, serviceClient, cancellationToken);
                        await ImportEntityAsync(entity, serviceClient, cancellationToken);
                        importedCount++;
                    }
                    else
                    {
                        var request = await BuildImportRequestAsync(row, hasHeader, serviceClient, cancellationToken);
                        if (request is null)
                        {
                            skippedCount++;
                            continue;
                        }

                        serviceClient.Execute(request);
                        importedCount++;
                    }
                }
                catch (Exception exception)
                {
                    failedCount++;
                    await context.Output.WriteLineAsync($"Failed to import row {row.RowNumber}: {exception.Message}");
                }
            }
        }
        else
        {
            var pendingRows = new List<ListRow>(batchSize);
            var pendingRequests = new OrganizationRequestCollection();

            foreach (var row in rows)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var request = await BuildImportRequestAsync(row, hasHeader, serviceClient, cancellationToken);
                    if (request is null)
                    {
                        skippedCount++;
                        continue;
                    }

                    pendingRows.Add(row);
                    pendingRequests.Add(request);
                }
                catch (Exception exception)
                {
                    failedCount++;
                    await context.Output.WriteLineAsync($"Failed to import row {row.RowNumber}: {exception.Message}");
                }

                if (pendingRequests.Count >= batchSize)
                {
                    var result = await ExecuteBatchAsync(context, serviceClient, pendingRows, pendingRequests, cancellationToken);
                    importedCount += result.Imported;
                    failedCount += result.Failed;
                    pendingRows.Clear();
                    pendingRequests = new OrganizationRequestCollection();
                }
            }

            if (pendingRequests.Count > 0)
            {
                var result = await ExecuteBatchAsync(context, serviceClient, pendingRows, pendingRequests, cancellationToken);
                importedCount += result.Imported;
                failedCount += result.Failed;
            }
        }

        var summary = new ImportExecutionSummary(rows.Count, importedCount, skippedCount, failedCount);
        await context.Output.WriteLineAsync(completionMessageFactory(summary));
        return failedCount == 0 ? 0 : 1;
    }

    protected virtual async Task ImportRowAsync(ListRow row, bool hasHeader, ServiceClient serviceClient, CancellationToken cancellationToken)
    {
        var entity = await MapRowToEntityAsync(row, hasHeader, serviceClient, cancellationToken);
        await ImportEntityAsync(entity, serviceClient, cancellationToken);
    }

    protected virtual Task<Entity> MapRowToEntityAsync(ListRow row, bool hasHeader, ServiceClient serviceClient, CancellationToken cancellationToken)
    {
        throw new NotSupportedException("MapRowToEntityAsync is not implemented. Override MapRowToEntityAsync or BuildImportRequestAsync.");
    }

    protected virtual Task ImportEntityAsync(Entity entity, ServiceClient serviceClient, CancellationToken cancellationToken)
    {
        serviceClient.Create(entity);
        return Task.CompletedTask;
    }

    protected static void AddIfValue(Entity entity, string attribute, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            entity[attribute] = value;
        }
    }

    protected virtual OrganizationRequest BuildImportRequest(Entity entity, ServiceClient serviceClient, ListRow row)
    {
        return new CreateRequest
        {
            Target = entity
        };
    }

    protected virtual async Task<OrganizationRequest?> BuildImportRequestAsync(
        ListRow row,
        bool hasHeader,
        ServiceClient serviceClient,
        CancellationToken cancellationToken)
    {
        var entity = await MapRowToEntityAsync(row, hasHeader, serviceClient, cancellationToken);
        return BuildImportRequest(entity, serviceClient, row);
    }

    private static async Task<(int Imported, int Failed)> ExecuteBatchAsync(
        CommandContext context,
        ServiceClient serviceClient,
        IReadOnlyList<ListRow> rows,
        OrganizationRequestCollection requests,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var executeRequest = new ExecuteMultipleRequest
        {
            Settings = new ExecuteMultipleSettings
            {
                ContinueOnError = true,
                ReturnResponses = true
            },
            Requests = requests
        };

        var response = (ExecuteMultipleResponse)serviceClient.Execute(executeRequest);
        var imported = requests.Count;
        var failed = 0;

        foreach (var responseItem in response.Responses)
        {
            if (responseItem.Fault is null)
            {
                continue;
            }

            failed++;
            imported--;
            var rowNumber = responseItem.RequestIndex >= 0 && responseItem.RequestIndex < rows.Count
                ? rows[responseItem.RequestIndex].RowNumber
                : -1;

            if (rowNumber > 0)
            {
                await context.Output.WriteLineAsync($"Failed to import row {rowNumber}: {responseItem.Fault.Message}");
            }
            else
            {
                await context.Output.WriteLineAsync($"Failed to import batched request {responseItem.RequestIndex}: {responseItem.Fault.Message}");
            }
        }

        return (imported, failed);
    }

    private bool ShouldUseBatch(IReadOnlyDictionary<string, string> arguments)
    {
        if (arguments.TryGetValue<bool>(out var noBatch, "NoBatch")
            && noBatch)
        {
            return false;
        }

        return true;
    }

    private bool IsOverridden(string methodName)
    {
        var method = GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        return method is not null && method.DeclaringType != typeof(DataverseEntityImportCommandBase);
    }
}

public readonly record struct ImportExecutionSummary(int Total, int Imported, int Skipped, int Failed);
