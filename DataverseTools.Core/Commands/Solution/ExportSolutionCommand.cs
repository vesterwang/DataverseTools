using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Solution;

public sealed class ExportSolutionCommand : IToolCommand
{
    private readonly ISolutionCommandOperations operations;

    public ExportSolutionCommand()
        : this(new DataverseSolutionCommandOperations())
    {
    }

    public ExportSolutionCommand(ISolutionCommandOperations operations)
    {
        this.operations = operations;
    }

    public string Name => "Export-Solution";
    public string Description => "Exports a solution from the active environment.";
    public string Usage => "Usage: Export-Solution -UniqueName <name> -Path <zipPath> [-Managed <true|false>]";

    [CommandArgument("UniqueName", Aliases = new[] { "Name" }, Required = true)]
    [CommandArgument("Path", Required = true)]
    [CommandArgument("Managed", ValueType = typeof(bool))]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var uniqueName, "UniqueName", "Name");
        arguments.TryGetValue<string>(out var outputPath, "Path");
        var managed = arguments.TryGetValue<bool>(out var managedValue, "Managed") && managedValue;

        var connection = await context.GetOrCreateConnectionAsync(cancellationToken);
        var solution = await operations.GetSolutionAsync(connection, uniqueName, cancellationToken);
        if (solution is null)
        {
            await context.Output.WriteLineAsync($"Solution '{uniqueName}' not found.");
            return 1;
        }

        var package = await operations.ExportSolutionAsync(connection, uniqueName, managed, cancellationToken);
        var directory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await File.WriteAllBytesAsync(outputPath, package, cancellationToken);
        await context.Output.WriteLineAsync($"Solution exported: {uniqueName} -> {outputPath} ({package.Length} bytes)");
        return 0;
    }
}
