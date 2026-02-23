using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Core.Dataverse;

public interface ISolutionErDiagramOperations
{
    Task<SolutionErDiagramModel?> GetDiagramModelAsync(ServiceClient connection, string solutionUniqueName, CancellationToken cancellationToken);
}

public sealed record SolutionErDiagramModel(
    IReadOnlyCollection<SolutionErEntity> Entities,
    IReadOnlyCollection<SolutionErRelationship> Relationships);

public sealed record SolutionErEntity(
    string LogicalName,
    string DisplayName,
    string SchemaName,
    IReadOnlyCollection<SolutionErField> Fields);

public sealed record SolutionErField(string LogicalName, string DisplayName, string TypeName);

public sealed record SolutionErRelationship(
    string SchemaName,
    string RelationshipType,
    string FromEntity,
    string ToEntity,
    string FromCardinality,
    string ToCardinality,
    string? AttributeName);
