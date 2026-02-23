using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using System.Diagnostics;

namespace DataverseTools.Core.Commands.Solution;

public sealed class GenerateErDiagramCommand : IToolCommand
{
    private readonly ISolutionErDiagramOperations operations;
    private readonly IFileLauncher fileLauncher;
    private readonly SolutionErDiagramHtmlWriter writer = new();

    public interface IFileLauncher
    {
        void Open(string path);
    }

    private sealed class DefaultFileLauncher : IFileLauncher
    {
        public void Open(string path)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            });
        }
    }

    public GenerateErDiagramCommand()
        : this(new DataverseSolutionErDiagramOperations(), new DefaultFileLauncher())
    {
    }

    public GenerateErDiagramCommand(
        ISolutionErDiagramOperations operations,
        IFileLauncher? fileLauncher = null)
    {
        this.operations = operations;
        this.fileLauncher = fileLauncher ?? new DefaultFileLauncher();
    }

    public string Name => "Generate-ErDiagram";
    public string Description => "Generates an interactive HTML ER diagram for entities and relationships in a solution.";
    public string Usage => "Usage: Generate-ErDiagram -Solution <name> [-Path <htmlPath>] [-ShowRelationshipLabels <true|false>]";

    [CommandArgument("Solution", Aliases = new[] { "UniqueName" }, Required = true)]
    [CommandArgument("Path", Aliases = new[] { "Out" })]
    [CommandArgument("ShowRelationshipLabels")]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var solutionName, "Solution", "UniqueName");
        arguments.TryGetValue<string>(out var outputPath, "Path", "Out");
        var showRelationshipLabels = arguments.TryGetValue<bool>(out var showLabelsValue, "ShowRelationshipLabels") && showLabelsValue;

        var environment = context.GetRequiredActiveEnvironment();
        var connection = await context.GetOrCreateConnectionAsync(cancellationToken);
        var model = await operations.GetDiagramModelAsync(connection, solutionName, cancellationToken);
        if (model is null)
        {
            await context.Output.WriteLineAsync($"Solution '{solutionName}' not found.");
            return 1;
        }

        var filteredRelationships = model.Relationships
            .Where(relationship => !string.Equals(relationship.FromEntity, relationship.ToEntity, StringComparison.OrdinalIgnoreCase))
            .GroupBy(relationship => BuildEntityPairKey(relationship.FromEntity, relationship.ToEntity), StringComparer.OrdinalIgnoreCase)
            .Select(group => group
                .OrderBy(relationship => GetRelationshipTypePriority(relationship.RelationshipType))
                .ThenBy(relationship => string.IsNullOrWhiteSpace(relationship.AttributeName) ? 1 : 0)
                .ThenBy(relationship => relationship.SchemaName, StringComparer.OrdinalIgnoreCase)
                .First())
            .ToArray();
        var filteredModel = new SolutionErDiagramModel(model.Entities, filteredRelationships);

        if (string.IsNullOrWhiteSpace(outputPath))
        {
            outputPath = Path.Combine(
                Directory.GetCurrentDirectory(),
                "solutions",
                environment.Name,
                solutionName,
                "er-diagram.html");
        }

        var generatedPath = writer.Write(outputPath, solutionName, environment.Name, filteredModel, showRelationshipLabels);

        await context.Output.WriteLineAsync($"ER diagram generated: {generatedPath}");
        await context.Output.WriteLineAsync($"Entities: {filteredModel.Entities.Count}");
        await context.Output.WriteLineAsync($"Relationships: {filteredModel.Relationships.Count}");

        try
        {
            fileLauncher.Open(generatedPath);
            await context.Output.WriteLineAsync("ER diagram opened in default browser.");
        }
        catch (Exception exception)
        {
            await context.Output.WriteLineAsync($"Unable to open ER diagram automatically: {exception.Message}");
        }

        return 0;
    }

    private static string BuildEntityPairKey(string entityA, string entityB)
    {
        var pair = new[] { entityA ?? string.Empty, entityB ?? string.Empty }
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return $"{pair[0]}|{pair[1]}";
    }

    private static int GetRelationshipTypePriority(string? relationshipType)
    {
        return relationshipType?.ToUpperInvariant() switch
        {
            "N:1" => 0,
            "1:N" => 0,
            "1:1" => 1,
            "N:N" => 2,
            _ => 3
        };
    }
}
