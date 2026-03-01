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
    public string Usage => "Usage: List-Solution [-Name <solutionName>]";

    [CommandArgument("Name", Aliases = new[] { "Solution" })]

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        var hasNameArgument = arguments.ContainsKey("Name") || arguments.ContainsKey("Solution");
        arguments.TryGetValue<string>(out var nameFilter, "Name", "Solution");
        if (hasNameArgument && (string.IsNullOrWhiteSpace(nameFilter) || string.Equals(nameFilter, "true", StringComparison.OrdinalIgnoreCase)))
        {
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        var connection = await context.GetOrCreateConnectionAsync(cancellationToken);
        var solutions = await operations.ListSolutionsAsync(connection, cancellationToken);

        if (!string.IsNullOrWhiteSpace(nameFilter))
        {
            solutions = solutions
                .Where(solution =>
                    solution.UniqueName.Contains(nameFilter, StringComparison.OrdinalIgnoreCase)
                    || solution.FriendlyName.Contains(nameFilter, StringComparison.OrdinalIgnoreCase))
                .ToArray();
        }

        if (solutions.Count == 0)
        {
            await context.Output.WriteLineAsync("No solutions found.");
            return 0;
        }

        foreach (var solution in solutions.OrderBy(s => s.UniqueName, StringComparer.OrdinalIgnoreCase))
        {
            var type = solution.IsManaged ? "Managed" : "Unmanaged";
            var visibility = solution.IsVisible ? "Visible" : "Hidden";
            await context.Output.WriteLineAsync($"{solution.UniqueName} ({solution.FriendlyName}) v{solution.Version} [{type}, {visibility}]");
        }

        return 0;
    }
}
