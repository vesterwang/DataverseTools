using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Solution;

public sealed class DeploySolutionCommand : IToolCommand, IArgumentValueCompletionProvider
{
    private readonly ISolutionCommandOperations operations;

    public DeploySolutionCommand()
        : this(new DataverseSolutionCommandOperations())
    {
    }

    public DeploySolutionCommand(ISolutionCommandOperations operations)
    {
        this.operations = operations;
    }

    public string Name => "Deploy-Solution";
    public string Description => "Deploys a solution from source environment to destination environment.";
    public string Usage => "Usage: Deploy-Solution -UniqueName <name> -Source <sourceEnv> -Destination <destinationEnv> [-Managed <true|false>] [-Path <exportZipPath>] [-OverwriteUnmanagedCustomizations <true|false>] [-PublishWorkflows <true|false>] [-HoldingSolution <true|false>]";
    public bool RequiresActiveEnvironment => false;

    [CommandArgument("UniqueName", Aliases = new[] { "Name" }, Required = true)]
    [CommandArgument("Source", Required = true)]
    [CommandArgument("Destination", Required = true)]
    [CommandArgument("Managed", ValueType = typeof(bool))]
    [CommandArgument("Path")]
    [CommandArgument("OverwriteUnmanagedCustomizations", ValueType = typeof(bool))]
    [CommandArgument("PublishWorkflows", ValueType = typeof(bool))]
    [CommandArgument("HoldingSolution", ValueType = typeof(bool))]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var uniqueName, "UniqueName", "Name");
        arguments.TryGetValue<string>(out var sourceEnvironmentName, "Source");
        arguments.TryGetValue<string>(out var destinationEnvironmentName, "Destination");
        arguments.TryGetValue<string>(out var exportPath, "Path");

        var managed = arguments.TryGetValue<bool>(out var managedValue, "Managed") && managedValue;
        var overwriteUnmanagedCustomizations = !arguments.TryGetValue<bool>(out var overwriteValue, "OverwriteUnmanagedCustomizations") || overwriteValue;
        var publishWorkflows = !arguments.TryGetValue<bool>(out var publishValue, "PublishWorkflows") || publishValue;
        var holdingSolution = arguments.TryGetValue<bool>(out var holdingValue, "HoldingSolution") && holdingValue;

        if (sourceEnvironmentName.Equals(destinationEnvironmentName, StringComparison.OrdinalIgnoreCase))
        {
            await context.Output.WriteLineAsync("Source and destination environments must be different.");
            return 1;
        }

        var sourceConnection = await context.CreateConnectionForEnvironmentAsync(sourceEnvironmentName, cancellationToken);
        var destinationConnection = await context.CreateConnectionForEnvironmentAsync(destinationEnvironmentName, cancellationToken);

        var sourceSolution = await operations.GetSolutionAsync(sourceConnection, uniqueName, cancellationToken);
        if (sourceSolution is null)
        {
            await context.Output.WriteLineAsync($"Solution '{uniqueName}' not found in source environment '{sourceEnvironmentName}'.");
            return 1;
        }

        await context.Output.WriteLineAsync($"Exporting solution '{uniqueName}' from '{sourceEnvironmentName}'...");
        var package = await operations.ExportSolutionAsync(sourceConnection, uniqueName, managed, cancellationToken);

        if (!string.IsNullOrWhiteSpace(exportPath))
        {
            var directory = Path.GetDirectoryName(exportPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await File.WriteAllBytesAsync(exportPath, package, cancellationToken);
            await context.Output.WriteLineAsync($"Export package saved: {exportPath}");
        }

        await context.Output.WriteLineAsync($"Importing solution '{uniqueName}' to '{destinationEnvironmentName}'...");
        await operations.ImportSolutionAsync(
            destinationConnection,
            package,
            overwriteUnmanagedCustomizations,
            publishWorkflows,
            holdingSolution,
            cancellationToken);

        await context.Output.WriteLineAsync(
            $"Solution deployed: {uniqueName} ({sourceEnvironmentName} -> {destinationEnvironmentName}), bytes: {package.Length}");
        return 0;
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
            && !argumentName.Equals("Destination", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        return context.Configuration.Environments
            .Select(environment => environment.Name)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToArray();
    }
}
