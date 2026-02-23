using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Query;

namespace DataverseTools.Core.Dataverse;

public sealed class DataverseSolutionErDiagramOperations : ISolutionErDiagramOperations
{
    public Task<SolutionErDiagramModel?> GetDiagramModelAsync(ServiceClient connection, string solutionUniqueName, CancellationToken cancellationToken)
    {
        var solution = GetSolution(connection, solutionUniqueName);
        if (solution is null)
        {
            return Task.FromResult<SolutionErDiagramModel?>(null);
        }

        var entityMetadataIds = GetSolutionEntityMetadataIds(connection, solution.Value);
        if (entityMetadataIds.Count == 0)
        {
            return Task.FromResult<SolutionErDiagramModel?>(new SolutionErDiagramModel([], []));
        }

        var allMetadata = GetAllEntityMetadata(connection);
        var selectedEntities = allMetadata
            .Where(metadata => metadata.MetadataId.HasValue && entityMetadataIds.Contains(metadata.MetadataId.Value))
            .ToArray();

        var entities = selectedEntities
            .Select(MapEntity)
            .OrderBy(entity => entity.LogicalName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var entityLogicalNames = new HashSet<string>(
            entities.Select(entity => entity.LogicalName),
            StringComparer.OrdinalIgnoreCase);

        var relationships = BuildRelationships(selectedEntities, entityLogicalNames)
            .OrderBy(relationship => relationship.FromEntity, StringComparer.OrdinalIgnoreCase)
            .ThenBy(relationship => relationship.ToEntity, StringComparer.OrdinalIgnoreCase)
            .ThenBy(relationship => relationship.SchemaName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return Task.FromResult<SolutionErDiagramModel?>(new SolutionErDiagramModel(entities, relationships));
    }

    private static Guid? GetSolution(ServiceClient connection, string solutionUniqueName)
    {
        var query = new QueryExpression("solution")
        {
            ColumnSet = new ColumnSet("solutionid")
        };
        query.Criteria.AddCondition("uniquename", ConditionOperator.Equal, solutionUniqueName);

        var solution = connection.RetrieveMultiple(query).Entities.FirstOrDefault();
        if (solution is null)
        {
            return null;
        }

        return solution.GetAttributeValue<Guid>("solutionid");
    }

    private static HashSet<Guid> GetSolutionEntityMetadataIds(ServiceClient connection, Guid solutionId)
    {
        var query = new QueryExpression("solutioncomponent")
        {
            ColumnSet = new ColumnSet("objectid", "componenttype")
        };
        query.Criteria.AddCondition("solutionid", ConditionOperator.Equal, solutionId);
        query.Criteria.AddCondition("componenttype", ConditionOperator.Equal, 1);

        var components = connection.RetrieveMultiple(query).Entities;
        var metadataIds = new HashSet<Guid>();
        foreach (var component in components)
        {
            var metadataId = component.GetAttributeValue<Guid?>("objectid");
            if (metadataId.HasValue)
            {
                metadataIds.Add(metadataId.Value);
            }
        }

        return metadataIds;
    }

    private static EntityMetadata[] GetAllEntityMetadata(ServiceClient connection)
    {
        var response = (RetrieveAllEntitiesResponse)connection.Execute(new RetrieveAllEntitiesRequest
        {
            EntityFilters = EntityFilters.Entity | EntityFilters.Attributes | EntityFilters.Relationships,
            RetrieveAsIfPublished = true
        });

        return response.EntityMetadata ?? [];
    }

    private static SolutionErEntity MapEntity(EntityMetadata metadata)
    {
        var logicalName = metadata.LogicalName ?? string.Empty;
        var displayName = metadata.DisplayName?.UserLocalizedLabel?.Label;
        if (string.IsNullOrWhiteSpace(displayName))
        {
            displayName = metadata.SchemaName;
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            displayName = logicalName;
        }

        var fields = (metadata.Attributes ?? [])
            .Where(attribute => !string.IsNullOrWhiteSpace(attribute.LogicalName))
            .Select(attribute =>
            {
                var fieldLogicalName = attribute.LogicalName ?? string.Empty;
                var fieldDisplayName = attribute.DisplayName?.UserLocalizedLabel?.Label;
                if (string.IsNullOrWhiteSpace(fieldDisplayName))
                {
                    fieldDisplayName = fieldLogicalName;
                }

                var typeName = attribute.AttributeTypeName?.Value
                    ?? attribute.AttributeType?.ToString()
                    ?? "Unknown";

                return new SolutionErField(fieldLogicalName, fieldDisplayName ?? fieldLogicalName, typeName);
            })
            .OrderBy(field => field.LogicalName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new SolutionErEntity(
            logicalName,
            displayName ?? logicalName,
            metadata.SchemaName ?? logicalName,
            fields);
    }

    private static IEnumerable<SolutionErRelationship> BuildRelationships(
        IReadOnlyCollection<EntityMetadata> selectedEntities,
        ISet<string> solutionEntities)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var metadata in selectedEntities)
        {
            foreach (var relationship in metadata.ManyToOneRelationships ?? [])
            {
                var fromEntity = relationship.ReferencingEntity;
                var toEntity = relationship.ReferencedEntity;
                var schemaName = relationship.SchemaName;

                if (string.IsNullOrWhiteSpace(fromEntity)
                    || string.IsNullOrWhiteSpace(toEntity)
                    || string.IsNullOrWhiteSpace(schemaName)
                    || string.Equals(fromEntity, toEntity, StringComparison.OrdinalIgnoreCase)
                    || !solutionEntities.Contains(fromEntity)
                    || !solutionEntities.Contains(toEntity))
                {
                    continue;
                }

                var key = $"N:1|{schemaName}|{fromEntity}|{toEntity}";
                if (!seen.Add(key))
                {
                    continue;
                }

                yield return new SolutionErRelationship(
                    schemaName,
                    "N:1",
                    fromEntity,
                    toEntity,
                    "N",
                    "1",
                    relationship.ReferencingAttribute);
            }

            foreach (var relationship in metadata.ManyToManyRelationships ?? [])
            {
                var entity1 = relationship.Entity1LogicalName;
                var entity2 = relationship.Entity2LogicalName;
                var schemaName = relationship.SchemaName;

                if (string.IsNullOrWhiteSpace(entity1)
                    || string.IsNullOrWhiteSpace(entity2)
                    || string.IsNullOrWhiteSpace(schemaName)
                    || string.Equals(entity1, entity2, StringComparison.OrdinalIgnoreCase)
                    || !solutionEntities.Contains(entity1)
                    || !solutionEntities.Contains(entity2))
                {
                    continue;
                }

                var ordered = new[] { entity1, entity2 }.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();
                var key = $"N:N|{schemaName}|{ordered[0]}|{ordered[1]}";
                if (!seen.Add(key))
                {
                    continue;
                }

                yield return new SolutionErRelationship(
                    schemaName,
                    "N:N",
                    ordered[0],
                    ordered[1],
                    "N",
                    "N",
                    null);
            }
        }
    }
}
