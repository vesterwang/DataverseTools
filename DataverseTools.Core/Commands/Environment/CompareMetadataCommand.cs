using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;
using System.Text.Json;

namespace DataverseTools.Core.Commands.Environment;

public sealed class CompareMetadataCommand : IToolCommand, IArgumentValueCompletionProvider
{
    public string Name => "Compare-Metadata";
    public string Description => "Compares metadata for an object between two environments.";
    public string Usage => "Usage: Compare-Metadata -Object <entity|optionset|webresource|securityrole|environmentvariable> -Name <logicalName> -Source <name> -Target <name>";
    public bool RequiresActiveEnvironment => false;

    [CommandArgument(
        "Object",
        Aliases = new[] { "ObjectType" },
        Required = true,
        AllowedValues = new[]
        {
            "entity",
            "optionset",
            "webresource",
            "securityrole",
            "environmentvariable"
        })]
    [CommandArgument("Name", Aliases = new[] { "ObjectName" }, Required = true)]
    [CommandArgument("Source", Aliases = new[] { "SourceEnvironment" }, Required = true)]
    [CommandArgument("Target", Aliases = new[] { "TargetEnvironment" }, Required = true)]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var objectType, "Object", "ObjectType");
        arguments.TryGetValue<string>(out var objectName, "Name", "ObjectName");
        arguments.TryGetValue<string>(out var sourceEnvironmentName, "Source", "SourceEnvironment");
        arguments.TryGetValue<string>(out var targetEnvironmentName, "Target", "TargetEnvironment");

        var normalizedObjectType = NormalizeObjectType(objectType);

        if (sourceEnvironmentName.Equals(targetEnvironmentName, StringComparison.OrdinalIgnoreCase))
        {
            await context.Output.WriteLineAsync("Source and target environments are the same. Nothing to compare.");
            return 0;
        }

        var sourceConnection = await context.CreateConnectionForEnvironmentAsync(sourceEnvironmentName, cancellationToken);
        var targetConnection = await context.CreateConnectionForEnvironmentAsync(targetEnvironmentName, cancellationToken);

        var sourceSnapshot = GetMetadataSnapshot(sourceConnection, normalizedObjectType, objectName);
        var targetSnapshot = GetMetadataSnapshot(targetConnection, normalizedObjectType, objectName);

        if (sourceSnapshot is null)
        {
            await context.Output.WriteLineAsync($"Object '{objectName}' ({normalizedObjectType}) not found in source environment '{sourceEnvironmentName}'.");
            return 1;
        }

        if (targetSnapshot is null)
        {
            await context.Output.WriteLineAsync($"Object '{objectName}' ({normalizedObjectType}) not found in target environment '{targetEnvironmentName}'.");
            return 1;
        }

        var differences = Compare(sourceSnapshot, targetSnapshot).ToArray();
        if (differences.Length == 0)
        {
            await context.Output.WriteLineAsync("No differences found.");
            return 0;
        }

        await context.Output.WriteLineAsync($"Differences found: {differences.Length}");
        foreach (var difference in differences)
        {
            await context.Output.WriteLineAsync($"- {difference}");
        }

        return 0;
    }

    private static string NormalizeObjectType(string objectType)
    {
        var normalized = objectType.Trim().ToLowerInvariant();
        return normalized switch
        {
            "entity" or "entitymetadata" => "entity",
            "optionset" or "globaloptionset" => "optionset",
            "webresource" or "webresources" => "webresource",
            "securityrole" or "secruityrole" or "role" => "securityrole",
            "environmentvariable" or "environmentvariables" or "envvar" => "environmentvariable",
            _ => normalized
        };
    }

    private static Dictionary<string, string>? GetMetadataSnapshot(ServiceClient connection, string objectType, string objectName)
    {
        return objectType switch
        {
            "entity" => GetEntitySnapshot(connection, objectName),
            "optionset" => GetOptionSetSnapshot(connection, objectName),
            "webresource" => GetWebResourceSnapshot(connection, objectName),
            "securityrole" => GetSecurityRoleSnapshot(connection, objectName),
            "environmentvariable" => GetEnvironmentVariableSnapshot(connection, objectName),
            _ => null
        };
    }

    private static Dictionary<string, string>? GetEntitySnapshot(IOrganizationService connection, string logicalName)
    {
        var response = (RetrieveEntityResponse)connection.Execute(new RetrieveEntityRequest
        {
            LogicalName = logicalName,
            EntityFilters = EntityFilters.Entity,
            RetrieveAsIfPublished = true
        });

        var metadata = response.EntityMetadata;
        if (metadata is null)
        {
            return null;
        }

        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["LogicalName"] = metadata.LogicalName ?? string.Empty,
            ["SchemaName"] = metadata.SchemaName ?? string.Empty,
            ["DisplayName"] = metadata.DisplayName?.UserLocalizedLabel?.Label ?? string.Empty,
            ["PrimaryIdAttribute"] = metadata.PrimaryIdAttribute ?? string.Empty,
            ["PrimaryNameAttribute"] = metadata.PrimaryNameAttribute ?? string.Empty,
            ["OwnershipType"] = metadata.OwnershipType?.ToString() ?? string.Empty,
            ["ObjectTypeCode"] = metadata.ObjectTypeCode?.ToString() ?? string.Empty,
            ["IsActivity"] = metadata.IsActivity?.ToString() ?? string.Empty,
            ["IsCustomEntity"] = metadata.IsCustomEntity?.ToString() ?? string.Empty
        };
    }

    private static Dictionary<string, string>? GetOptionSetSnapshot(IOrganizationService connection, string optionSetName)
    {
        var response = (RetrieveOptionSetResponse)connection.Execute(new RetrieveOptionSetRequest
        {
            Name = optionSetName
        });

        var metadata = response.OptionSetMetadata;
        if (metadata is null)
        {
            return null;
        }

        var values = metadata switch
        {
            OptionSetMetadata picklist => picklist.Options
                .Where(option => option.Value.HasValue)
                .Select(option => new
                {
                    Value = option.Value!.Value,
                    Label = option.Label?.UserLocalizedLabel?.Label ?? string.Empty
                })
                .OrderBy(option => option.Value)
                .ToArray(),
            BooleanOptionSetMetadata booleanOptionSet => new[]
            {
                new { Value = 0, Label = booleanOptionSet.FalseOption?.Label?.UserLocalizedLabel?.Label ?? string.Empty },
                new { Value = 1, Label = booleanOptionSet.TrueOption?.Label?.UserLocalizedLabel?.Label ?? string.Empty }
            },
            _ => []
        };

        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Name"] = metadata.Name ?? string.Empty,
            ["DisplayName"] = metadata.DisplayName?.UserLocalizedLabel?.Label ?? string.Empty,
            ["IsGlobal"] = metadata.IsGlobal?.ToString() ?? string.Empty,
            ["OptionCount"] = values.Length.ToString(),
            ["Options"] = JsonSerializer.Serialize(values)
        };
    }

    private static Dictionary<string, string>? GetWebResourceSnapshot(IOrganizationService connection, string webResourceName)
    {
        var query = new QueryExpression("webresource")
        {
            ColumnSet = new ColumnSet("name", "displayname", "webresourcetype", "iscustomizable", "modifiedon")
        };
        query.Criteria.AddCondition("name", ConditionOperator.Equal, webResourceName);

        var entity = connection.RetrieveMultiple(query).Entities.FirstOrDefault();
        if (entity is null)
        {
            return null;
        }

        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Name"] = entity.GetAttributeValue<string>("name") ?? string.Empty,
            ["DisplayName"] = entity.GetAttributeValue<string>("displayname") ?? string.Empty,
            ["WebResourceType"] = entity.GetAttributeValue<OptionSetValue>("webresourcetype")?.Value.ToString() ?? string.Empty,
            ["IsCustomizable"] = entity.GetAttributeValue<BooleanManagedProperty>("iscustomizable")?.Value.ToString() ?? string.Empty,
            ["ModifiedOn"] = entity.GetAttributeValue<DateTime?>("modifiedon")?.ToString("O") ?? string.Empty
        };
    }

    private static Dictionary<string, string>? GetSecurityRoleSnapshot(IOrganizationService connection, string roleName)
    {
        var query = new QueryExpression("role")
        {
            ColumnSet = new ColumnSet("name", "roleid", "businessunitid", "parentrootroleid", "iscustomizable")
        };
        query.Criteria.AddCondition("name", ConditionOperator.Equal, roleName);

        var entity = connection.RetrieveMultiple(query).Entities.FirstOrDefault();
        if (entity is null)
        {
            return null;
        }

        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Name"] = entity.GetAttributeValue<string>("name") ?? string.Empty,
            ["RoleId"] = entity.GetAttributeValue<Guid>("roleid").ToString(),
            ["BusinessUnitId"] = entity.GetAttributeValue<EntityReference>("businessunitid")?.Id.ToString() ?? string.Empty,
            ["ParentRootRoleId"] = entity.GetAttributeValue<EntityReference>("parentrootroleid")?.Id.ToString() ?? string.Empty,
            ["IsCustomizable"] = entity.GetAttributeValue<BooleanManagedProperty>("iscustomizable")?.Value.ToString() ?? string.Empty
        };
    }

    private static Dictionary<string, string>? GetEnvironmentVariableSnapshot(IOrganizationService connection, string variableName)
    {
        var query = new QueryExpression("environmentvariabledefinition")
        {
            ColumnSet = new ColumnSet("schemaname", "displayname", "type", "defaultvalue", "valueschema", "environmentvariabledefinitionid")
        };
        query.Criteria.FilterOperator = LogicalOperator.Or;
        query.Criteria.AddCondition("schemaname", ConditionOperator.Equal, variableName);
        query.Criteria.AddCondition("displayname", ConditionOperator.Equal, variableName);

        var definition = connection.RetrieveMultiple(query).Entities.FirstOrDefault();
        if (definition is null)
        {
            return null;
        }

        var definitionId = definition.GetAttributeValue<Guid>("environmentvariabledefinitionid");
        string? currentValue = null;

        var valueQuery = new QueryExpression("environmentvariablevalue")
        {
            ColumnSet = new ColumnSet("value", "environmentvariabledefinitionid")
        };
        valueQuery.Criteria.AddCondition("environmentvariabledefinitionid", ConditionOperator.Equal, definitionId);

        var valueEntity = connection.RetrieveMultiple(valueQuery).Entities.FirstOrDefault();
        if (valueEntity is not null)
        {
            currentValue = valueEntity.GetAttributeValue<string>("value");
        }

        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["SchemaName"] = definition.GetAttributeValue<string>("schemaname") ?? string.Empty,
            ["DisplayName"] = definition.GetAttributeValue<string>("displayname") ?? string.Empty,
            ["Type"] = definition.GetAttributeValue<OptionSetValue>("type")?.Value.ToString() ?? string.Empty,
            ["DefaultValue"] = definition.GetAttributeValue<string>("defaultvalue") ?? string.Empty,
            ["CurrentValue"] = currentValue ?? string.Empty,
            ["ValueSchema"] = definition.GetAttributeValue<string>("valueschema") ?? string.Empty
        };
    }

    private static IEnumerable<string> Compare(Dictionary<string, string> source, Dictionary<string, string> target)
    {
        var keys = source.Keys.Union(target.Keys, StringComparer.OrdinalIgnoreCase)
            .OrderBy(key => key, StringComparer.OrdinalIgnoreCase);

        foreach (var key in keys)
        {
            source.TryGetValue(key, out var sourceValue);
            target.TryGetValue(key, out var targetValue);
            sourceValue ??= string.Empty;
            targetValue ??= string.Empty;

            if (!string.Equals(sourceValue, targetValue, StringComparison.Ordinal))
            {
                yield return $"{key}: source='{sourceValue}' target='{targetValue}'";
            }
        }
    }

    public IEnumerable<string> GetArgumentValueSuggestions(
        CommandContext context,
        string argumentName,
        IReadOnlyDictionary<string, string> assignedArguments,
        string? prefix)
    {
        _ = assignedArguments;
        _ = prefix;

        if (!argumentName.Equals("Source", StringComparison.OrdinalIgnoreCase)
            && !argumentName.Equals("SourceEnvironment", StringComparison.OrdinalIgnoreCase)
            && !argumentName.Equals("Target", StringComparison.OrdinalIgnoreCase)
            && !argumentName.Equals("TargetEnvironment", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        return context.Configuration.Environments
            .Select(environment => environment.Name)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToArray();
    }
}
