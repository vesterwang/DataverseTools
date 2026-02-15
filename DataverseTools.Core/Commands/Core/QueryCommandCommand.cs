using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Core;

public sealed class QueryCommandCommand : IToolCommand
{
    public string Name => "Query-Command";
    public string Description => "Queries command names by keyword.";

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetValue("Name", out var query) || string.IsNullOrWhiteSpace(query))
        {
            await context.Output.WriteLineAsync("Usage: Query-Command -Name <text>");
            return 1;
        }

        var activeMatches = context.Commands
            .Where(command => command.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderBy(command => command.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var disabledMatches = context.Configuration.DisabledCommands
            .Where(commandName => commandName.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderBy(commandName => commandName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (activeMatches.Length == 0 && disabledMatches.Length == 0)
        {
            await context.Output.WriteLineAsync($"No commands matched '{query}'.");
            return 0;
        }

        if (activeMatches.Length > 0)
        {
            await context.Output.WriteLineAsync("Active matches:");
            foreach (var command in activeMatches)
            {
                await context.Output.WriteLineAsync($"- {command.Name} [{command.GetCategory()}]: {command.Description}");
            }
        }

        if (disabledMatches.Length > 0)
        {
            await context.Output.WriteLineAsync("Disabled matches:");
            foreach (var commandName in disabledMatches)
            {
                await context.Output.WriteLineAsync($"- {commandName}");
            }
        }

        return 0;
    }
}
