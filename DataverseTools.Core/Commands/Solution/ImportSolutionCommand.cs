using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Solution;

public sealed class ImportSolutionCommand : IToolCommand
{
    private readonly ISolutionCommandOperations operations;

    public ImportSolutionCommand()
        : this(new DataverseSolutionCommandOperations())
    {
    }

    public ImportSolutionCommand(ISolutionCommandOperations operations)
    {
        this.operations = operations;
    }

    public string Name => "Import-Solution";
    public string Description => "Imports a solution package into the active environment.";
    public string Usage => "Usage: Import-Solution -Path <zipPath> [-OverwriteUnmanagedCustomizations <true|false>] [-PublishWorkflows <true|false>] [-HoldingSolution <true|false>]";

    [CommandArgument("Path", Required = true)]
    [CommandArgument("OverwriteUnmanagedCustomizations", ValueType = typeof(bool))]
    [CommandArgument("PublishWorkflows", ValueType = typeof(bool))]
    [CommandArgument("HoldingSolution", ValueType = typeof(bool))]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var packagePath, "Path");
        var overwriteUnmanagedCustomizations = !arguments.TryGetValue<bool>(out var overwriteValue, "OverwriteUnmanagedCustomizations") || overwriteValue;
        var publishWorkflows = !arguments.TryGetValue<bool>(out var publishValue, "PublishWorkflows") || publishValue;
        var holdingSolution = arguments.TryGetValue<bool>(out var holdingValue, "HoldingSolution") && holdingValue;

        if (!File.Exists(packagePath))
        {
            await context.Output.WriteLineAsync($"File '{packagePath}' not found.");
            return 1;
        }

        var package = await File.ReadAllBytesAsync(packagePath, cancellationToken);
        var connection = await context.GetOrCreateConnectionAsync(cancellationToken);
        await operations.ImportSolutionAsync(
            connection,
            package,
            overwriteUnmanagedCustomizations,
            publishWorkflows,
            holdingSolution,
            cancellationToken);

        await context.Output.WriteLineAsync($"Solution imported from: {packagePath}");
        return 0;
    }
}
