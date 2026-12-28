using System.ServiceModel;
using System.Text.Json;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace DataverseTools.Core.Dataverse;

public sealed record SolutionCleanupDependency(Guid ObjectId, int ComponentType, string ComponentTypeName, string DependencyType)
{
    public string? Name { get; init; }
    public string? RecordTable { get; init; }
    public string? Status { get; init; }
    public bool IsCloudFlow { get; init; }
    public string? DetailsError { get; init; }
}

public sealed record SolutionCleanupItem(
    Guid Id,
    int ComponentType,
    string SchemaName,
    string DisplayName,
    bool IsManaged,
    IReadOnlyList<SolutionCleanupDependency>? Dependencies,
    string? DependencyError,
    bool IsDuplicate)
{
    public string? TypeLabel { get; init; }
    public IReadOnlyList<SolutionJavaScriptReference>? JavaScriptReferences { get; init; }
    public string? JavaScriptScanError { get; init; }
    public bool CanDelete => !IsManaged && Dependencies is { Count: 0 } && DependencyError is null
        && (ComponentType != SolutionCleanupOperations.EnvironmentVariable
            || (JavaScriptScanError is null && JavaScriptReferences is { Count: 0 }));
}

public sealed record SolutionCleanupReport(string UniqueName, bool IsManaged, IReadOnlyList<SolutionCleanupItem> Items);

public sealed class SolutionCleanupOperations
{
    internal const int EnvironmentVariable = 380;
    internal const int ConnectionReference = 10000; // Cleanup UI category, not a Dataverse component code.

    private sealed record Component(int Type, string Table, string SchemaColumn, string NameColumn);
    private const string DetailsAlias = "details";

    private static readonly Component[] Components =
    [
        new(EnvironmentVariable, "environmentvariabledefinition", "schemaname", "displayname"),
        new(ConnectionReference, "connectionreference", "connectionreferencelogicalname", "connectionreferencedisplayname")
    ];

    public string GenerateDeploymentSettingsTemplate(IOrganizationService service, string solutionUniqueName, CancellationToken cancellationToken)
    {
        var solution = GetSolution(service, solutionUniqueName, cancellationToken);
        var variables = new List<object>();
        var references = new List<object>();
        foreach (var component in Components)
        foreach (var members in GetMembers(service, solution.Id, component, cancellationToken))
        {
            var member = members.First();
            var name = GetDetail<string>(member, component.SchemaColumn);
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new InvalidOperationException($"Schema/logical name was not returned for component {members.Key}.");
            }

            if (component.Type == EnvironmentVariable)
            {
                variables.Add(new { SchemaName = name, Value = string.Empty });
            }
            else
            {
                var connectorId = GetDetail<string>(member, "connectorid");
                if (string.IsNullOrWhiteSpace(connectorId))
                {
                    throw new InvalidOperationException($"Connector ID was not returned for connection reference '{name}'.");
                }

                references.Add(new { LogicalName = name, ConnectionId = string.Empty, ConnectorId = connectorId });
            }
        }

        return JsonSerializer.Serialize(new { EnvironmentVariables = variables, ConnectionReferences = references },
            new JsonSerializerOptions { WriteIndented = true });
    }

    public SolutionCleanupReport Review(IOrganizationService service, string solutionUniqueName, CancellationToken cancellationToken)
    {
        var solution = GetSolution(service, solutionUniqueName, cancellationToken);
        var items = new List<SolutionCleanupItem>();
        var dependencyDetails = new Dictionary<(int, Guid), SolutionCleanupDependency>();
        var solutionIsManaged = IsManaged(solution);
        foreach (var component in Components)
        foreach (var members in GetMembers(service, solution.Id, component, cancellationToken))
        {
            var member = members.First();
            var id = members.Key;
            var dependencyType = GetDependencyComponentType(members);
            IReadOnlyList<SolutionCleanupDependency>? dependencies = null;
            string? error = null;
            if (dependencyType is not int type)
            {
                error = "Dataverse did not return an unambiguous solution component type.";
            }
            else
            {
                try
                {
                    dependencies = GetDependencies(service, type, id, cancellationToken)
                        .Select(dependency => GetDependencyDetails(service, dependency, dependencyDetails, cancellationToken))
                        .ToArray();
                }
                catch (FaultException<OrganizationServiceFault> exception)
                {
                    error = exception.Message;
                }
            }

            items.Add(new SolutionCleanupItem(
                id, component.Type,
                GetDetail<string>(member, component.SchemaColumn) ?? string.Empty,
                GetDetail<string>(member, component.NameColumn) ?? string.Empty,
                solutionIsManaged || IsComponentManaged(member, id),
                dependencies, error, false)
            {
                TypeLabel = GetTypeLabel(member, component)
            });
        }

        var variables = items.Where(item => item.ComponentType == EnvironmentVariable)
            .Select(item => (item.Id, item.SchemaName)).ToArray();
        IReadOnlyDictionary<Guid, IReadOnlyList<SolutionJavaScriptReference>>? javaScriptReferences = null;
        string? javaScriptScanError = null;
        try
        {
            javaScriptReferences = SolutionJavaScriptReferenceScan.Scan(service, solution.Id, variables, cancellationToken);
        }
        catch (Exception exception) when (exception is FaultException<OrganizationServiceFault> or InvalidDataException)
        {
            javaScriptScanError = exception.Message;
        }

        var duplicateKeys = items
            .Where(item => !string.IsNullOrWhiteSpace(item.DisplayName))
            .GroupBy(item => (item.ComponentType, Name: item.DisplayName.Trim().ToUpperInvariant()))
            .Where(group => group.Select(item => item.Id).Distinct().Count() > 1)
            .Select(group => group.Key)
            .ToHashSet();
        return new SolutionCleanupReport(solutionUniqueName, solutionIsManaged, items
            .Select(item => item with
            {
                IsDuplicate = duplicateKeys.Contains((item.ComponentType, item.DisplayName.Trim().ToUpperInvariant())),
                JavaScriptReferences = item.ComponentType == EnvironmentVariable ? javaScriptReferences?[item.Id] : null,
                JavaScriptScanError = item.ComponentType == EnvironmentVariable
                    ? javaScriptScanError ?? (string.IsNullOrWhiteSpace(item.SchemaName) ? "Environment variable schema name was not returned." : null)
                    : null
            })
            .OrderBy(item => item.ComponentType)
            .ThenBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToArray());
    }

    public void Delete(IOrganizationService service, string solutionUniqueName, int componentType, Guid id, CancellationToken cancellationToken)
    {
        var component = GetComponent(componentType);
        if (id == Guid.Empty)
        {
            throw new ArgumentException("A component ID is required.", nameof(id));
        }

        var solution = GetSolution(service, solutionUniqueName, cancellationToken);
        if (IsManaged(solution))
        {
            throw new InvalidOperationException("Managed solutions are read-only.");
        }

        var members = GetMembers(service, solution.Id, component, cancellationToken, id).SingleOrDefault();
        if (members is null)
        {
            throw new InvalidOperationException("The component is no longer in the selected solution. Refresh the review.");
        }

        var member = members.First();
        if (IsComponentManaged(member, id))
        {
            throw new InvalidOperationException("Managed components cannot be deleted.");
        }

        var dependencyType = GetDependencyComponentType(members)
            ?? throw new InvalidOperationException("Dataverse did not return an unambiguous solution component type.");
        if (GetDependencies(service, dependencyType, id, cancellationToken).Count != 0)
        {
            throw new InvalidOperationException("The component has dependencies and cannot be deleted. Refresh the review.");
        }

        if (componentType == EnvironmentVariable)
        {
            var schemaName = GetDetail<string>(member, component.SchemaColumn);
            if (string.IsNullOrWhiteSpace(schemaName))
            {
                throw new InvalidOperationException("Environment variable schema name was not returned.");
            }
            var references = SolutionJavaScriptReferenceScan.Scan(service, solution.Id, [(id, schemaName)], cancellationToken);
            if (references[id].Count != 0)
            {
                throw new InvalidOperationException("JavaScript web resources in this solution refer to the variable. Refresh the review.");
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        // Dataverse performs the final dependency/privilege check if state changes after our check.
        service.Delete(component.Table, id);
    }

    private static Component GetComponent(int type) =>
        Components.FirstOrDefault(component => component.Type == type)
        ?? throw new ArgumentException("Only environment variable definitions and connection references are supported.", nameof(type));

    private static bool IsManaged(Entity entity) =>
        entity.GetAttributeValue<bool?>("ismanaged")
        ?? throw new InvalidOperationException($"Managed status was not returned for {entity.LogicalName} {entity.Id}.");

    private static Entity GetSolution(IOrganizationService service, string uniqueName, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(uniqueName))
        {
            throw new ArgumentException("A solution unique name is required.", nameof(uniqueName));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var query = new QueryExpression("solution") { ColumnSet = new ColumnSet("ismanaged"), TopCount = 1 };
        query.Criteria.AddCondition("uniquename", ConditionOperator.Equal, uniqueName);
        return service.RetrieveMultiple(query).Entities.FirstOrDefault()
            ?? throw new InvalidOperationException($"Solution '{uniqueName}' was not found.");
    }

    private static IEnumerable<IGrouping<Guid, Entity>> GetMembers(IOrganizationService service, Guid solutionId,
        Component component, CancellationToken cancellationToken, Guid? itemId = null)
    {
        var query = new QueryExpression("solutioncomponent")
        {
            ColumnSet = new ColumnSet("objectid", "componenttype"),
            PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 }
        };
        query.Criteria.AddCondition("solutionid", ConditionOperator.Equal, solutionId);
        if (itemId is Guid id)
        {
            query.Criteria.AddCondition("objectid", ConditionOperator.Equal, id);
        }

        if (component.Type == EnvironmentVariable)
        {
            query.Criteria.AddCondition("componenttype", ConditionOperator.Equal, EnvironmentVariable);
        }

        // The typed join finds connection references even when their component code is not in the published choices.
        var details = query.AddLink(component.Table, "objectid", component.Table + "id", JoinOperator.Inner);
        details.EntityAlias = DetailsAlias;
        details.Columns = itemId.HasValue
            ? new ColumnSet("ismanaged", component.SchemaColumn)
            : component.Type == EnvironmentVariable
                ? new ColumnSet("ismanaged", component.SchemaColumn, component.NameColumn, "type")
                : new ColumnSet("ismanaged", component.SchemaColumn, component.NameColumn, "connectorid", "customconnectorid");
        query.AddOrder("solutioncomponentid", OrderType.Ascending);
        var members = new List<Entity>();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var page = service.RetrieveMultiple(query);
            members.AddRange(page.Entities);

            if (!page.MoreRecords)
            {
                return members.GroupBy(member => member.GetAttributeValue<Guid>("objectid"));
            }

            query.PageInfo.PageNumber++;
            query.PageInfo.PagingCookie = page.PagingCookie;
        }
    }

    private static int? GetDependencyComponentType(IEnumerable<Entity> members)
    {
        var codes = members.Select(member => member.GetAttributeValue<OptionSetValue>("componenttype")?.Value)
            .Distinct().Take(2).ToArray();
        return codes is [> 0] ? codes[0] : null;
    }

    private static T? GetDetail<T>(Entity member, string column) =>
        member.GetAttributeValue<AliasedValue>($"{DetailsAlias}.{column}")?.Value is T value ? value : default;

    private static bool IsComponentManaged(Entity member, Guid id) =>
        GetDetail<bool?>(member, "ismanaged")
        ?? throw new InvalidOperationException($"Managed status was not returned for component {id}.");

    private static string? GetTypeLabel(Entity member, Component component)
    {
        if (component.Type == EnvironmentVariable)
        {
            return member.FormattedValues.TryGetValue($"{DetailsAlias}.type", out var label)
                ? label
                : GetDetail<OptionSetValue>(member, "type")?.Value switch
                {
                    100000000 => "Text",
                    100000001 => "Decimal",
                    100000002 => "Two Options",
                    100000003 => "JSON",
                    100000004 => "Data Source",
                    100000005 => "Secret",
                    int code => $"Type {code}",
                    _ => null
                };
        }

        var customConnectorName = GetDetail<EntityReference>(member, "customconnectorid")?.Name;
        if (!string.IsNullOrWhiteSpace(customConnectorName))
        {
            return customConnectorName;
        }

        var connectorId = GetDetail<string>(member, "connectorid")?.Trim().TrimEnd('/');
        return string.IsNullOrEmpty(connectorId) ? null : connectorId[(connectorId.LastIndexOf('/') + 1)..];
    }

    private static IReadOnlyList<SolutionCleanupDependency> GetDependencies(
        IOrganizationService service, int componentType, Guid id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var response = (RetrieveDependenciesForDeleteResponse)service.Execute(new RetrieveDependenciesForDeleteRequest
        {
            ComponentType = componentType,
            ObjectId = id
        });
        if (response.EntityCollection is null)
        {
            throw new InvalidOperationException("Dataverse did not return dependency information.");
        }

        return response.EntityCollection.Entities.Select(dependency =>
        {
            var type = dependency.GetAttributeValue<OptionSetValue>("dependentcomponenttype")?.Value
                ?? throw new InvalidOperationException("A dependency component type was not returned.");
            var typeName = dependency.FormattedValues.TryGetValue("dependentcomponenttype", out var label)
                ? label : type switch
                {
                    29 => "Workflow / cloud flow",
                    60 => "System form",
                    61 => "Web resource",
                    300 => "Canvas app",
                    380 => "Environment variable definition",
                    381 => "Environment variable value",
                    _ => $"Component type {type}"
                };
            var dependencyType = dependency.FormattedValues.TryGetValue("dependencytype", out var kind)
                ? kind : dependency.GetAttributeValue<OptionSetValue>("dependencytype")?.Value switch
                {
                    1 => "Solution Internal",
                    2 => "Published",
                    4 => "Unpublished",
                    int code => $"Dependency type {code}",
                    _ => "Unknown dependency status"
                };
            return new SolutionCleanupDependency(
                dependency.GetAttributeValue<Guid>("dependentcomponentobjectid"), type, typeName, dependencyType);
        }).ToArray();
    }

    private static SolutionCleanupDependency GetDependencyDetails(IOrganizationService service, SolutionCleanupDependency dependency,
        Dictionary<(int, Guid), SolutionCleanupDependency> cache, CancellationToken cancellationToken)
    {
        var key = (dependency.ComponentType, dependency.ObjectId);
        if (cache.TryGetValue(key, out var cached))
        {
            return cached with { DependencyType = dependency.DependencyType };
        }

        var (table, nameColumn, statusColumn) = dependency.ComponentType switch
        {
            29 => ("workflow", "name", "statecode"),
            26 => ("savedquery", "name", "statecode"),
            60 => ("systemform", "name", "formactivationstate"),
            61 => ("webresource", "displayname", null),
            80 => ("appmodule", "name", "statecode"),
            300 => ("canvasapp", "displayname", "status"),
            380 => ("environmentvariabledefinition", "displayname", "statecode"),
            _ => (null, null, null)
        };
        if (table is null || nameColumn is null || dependency.ObjectId == Guid.Empty)
        {
            return dependency;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var columns = new ColumnSet(nameColumn);
        if (statusColumn is not null) columns.AddColumn(statusColumn);
        if (table == "workflow") columns.AddColumn("category");

        SolutionCleanupDependency details;
        try
        {
            var record = service.Retrieve(table, dependency.ObjectId, columns);
            var isCloudFlow = table == "workflow" && record.GetAttributeValue<OptionSetValue>("category")?.Value == 5;
            string? status = null;
            if (isCloudFlow)
            {
                status = record.GetAttributeValue<OptionSetValue>("statecode")?.Value switch
                {
                    0 => "Off",
                    1 => "On",
                    2 => "Suspended",
                    _ => null
                };
            }

            if (status is null && statusColumn is not null && record.FormattedValues.TryGetValue(statusColumn, out var label))
            {
                status = label;
            }

            details = dependency with
            {
                Name = record.GetAttributeValue<string>(nameColumn),
                RecordTable = table,
                Status = status,
                IsCloudFlow = isCloudFlow
            };
        }
        catch (FaultException<OrganizationServiceFault> exception)
        {
            details = dependency with { DetailsError = exception.Message };
        }

        cache.Add(key, details);
        return details;
    }
}
