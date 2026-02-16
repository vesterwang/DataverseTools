using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Solution;

public sealed class ListSolutionCommand : IToolCommand
{
    private readonly ISolutionCommandOperations operations;

    public ListSolutionCommand()
        : this(new DataverseSolutionCommandOperations())
    {
    }

    public ListSolutionCommand(ISolutionCommandOperations operations)
    {
        this.operations = operations;
    }

    public string Name => "List-Solution";
    public string Description => "Lists solutions in the active environment.";
    public string Usage => "Usage: List-Solution";

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        var connection = await context.GetOrCreateConnectionAsync(cancellationToken);
        var solutions = await operations.ListSolutionsAsync(connection, cancellationToken);

        if (solutions.Count == 0)
        {
            await context.Output.WriteLineAsync("No solutions found.");
            return 0;
        }

        foreach (var solution in solutions)
        {
            var type = solution.IsManaged ? "Managed" : "Unmanaged";
            var visibility = solution.IsVisible ? "Visible" : "Hidden";
            await context.Output.WriteLineAsync($"{solution.UniqueName} ({solution.FriendlyName}) v{solution.Version} [{type}, {visibility}]");
        }

        return 0;
    }
}
