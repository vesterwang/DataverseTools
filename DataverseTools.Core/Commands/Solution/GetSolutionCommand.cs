using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Solution;

public sealed class GetSolutionCommand : IToolCommand
{
    private readonly ISolutionCommandOperations operations;

    public GetSolutionCommand()
        : this(new DataverseSolutionCommandOperations())
    {
    }

    public GetSolutionCommand(ISolutionCommandOperations operations)
    {
        this.operations = operations;
    }

    public string Name => "Get-Solution";
    public string Description => "Gets a solution from the active environment by unique name.";
    public string Usage => "Usage: Get-Solution -UniqueName <name>";

    [CommandArgument("UniqueName", Aliases = new[] { "Name" }, Required = true)]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var uniqueName, "UniqueName", "Name");

        var connection = await context.GetOrCreateConnectionAsync(cancellationToken);
        var solution = await operations.GetSolutionAsync(connection, uniqueName, cancellationToken);
        if (solution is null)
        {
            await context.Output.WriteLineAsync($"Solution '{uniqueName}' not found.");
            return 1;
        }

        await context.Output.WriteLineAsync($"SolutionId: {solution.SolutionId}");
        await context.Output.WriteLineAsync($"UniqueName: {solution.UniqueName}");
        await context.Output.WriteLineAsync($"FriendlyName: {solution.FriendlyName}");
        await context.Output.WriteLineAsync($"Version: {solution.Version}");
        await context.Output.WriteLineAsync($"Managed: {solution.IsManaged}");
        await context.Output.WriteLineAsync($"Visible: {solution.IsVisible}");

        return 0;
    }
}
