using Microsoft.Crm.Sdk.Messages;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk.Query;

namespace DataverseTools.Core.Dataverse;

public sealed class DataverseSolutionCommandOperations : ISolutionCommandOperations
{
    public Task<IReadOnlyCollection<SolutionSummary>> ListSolutionsAsync(ServiceClient connection, CancellationToken cancellationToken)
    {
        var query = new QueryExpression("solution")
        {
            ColumnSet = new ColumnSet("solutionid", "uniquename", "friendlyname", "version", "ismanaged", "isvisible", "modifiedon")
        };
        query.AddOrder("uniquename", OrderType.Ascending);

        var entities = connection.RetrieveMultiple(query).Entities;
        var result = entities
            .Select(Map)
            .OrderBy(solution => solution.UniqueName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return Task.FromResult<IReadOnlyCollection<SolutionSummary>>(result);
    }

    public Task<SolutionSummary?> GetSolutionAsync(ServiceClient connection, string uniqueName, CancellationToken cancellationToken)
    {
        var query = new QueryExpression("solution")
        {
            ColumnSet = new ColumnSet("solutionid", "uniquename", "friendlyname", "version", "ismanaged", "isvisible", "modifiedon")
        };
        query.Criteria.AddCondition("uniquename", ConditionOperator.Equal, uniqueName);

        var entity = connection.RetrieveMultiple(query).Entities.FirstOrDefault();
        var solution = entity is null ? null : Map(entity);
        return Task.FromResult(solution);
    }

    public Task<byte[]> ExportSolutionAsync(ServiceClient connection, string uniqueName, bool managed, CancellationToken cancellationToken)
    {
        var response = (ExportSolutionResponse)connection.Execute(new ExportSolutionRequest
        {
            SolutionName = uniqueName,
            Managed = managed
        });

        return Task.FromResult(response.ExportSolutionFile);
    }

    public Task ImportSolutionAsync(
        ServiceClient connection,
        byte[] package,
        bool overwriteUnmanagedCustomizations,
        bool publishWorkflows,
        bool holdingSolution,
        CancellationToken cancellationToken)
    {
        connection.Execute(new ImportSolutionRequest
        {
            CustomizationFile = package,
            OverwriteUnmanagedCustomizations = overwriteUnmanagedCustomizations,
            PublishWorkflows = publishWorkflows,
            HoldingSolution = holdingSolution
        });

        return Task.CompletedTask;
    }

    private static SolutionSummary Map(Microsoft.Xrm.Sdk.Entity entity)
    {
        return new SolutionSummary(
            entity.GetAttributeValue<Guid>("solutionid"),
            entity.GetAttributeValue<string>("uniquename") ?? string.Empty,
            entity.GetAttributeValue<string>("friendlyname") ?? string.Empty,
            entity.GetAttributeValue<string>("version") ?? string.Empty,
            entity.GetAttributeValue<bool?>("ismanaged") ?? false,
            entity.GetAttributeValue<bool?>("isvisible") ?? false,
            entity.GetAttributeValue<DateTime?>("modifiedon") is DateTime modifiedOn
                ? new DateTimeOffset(modifiedOn.ToUniversalTime())
                : null);
    }
}
