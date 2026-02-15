using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Core;

public sealed class ListCommandCommand : IToolCommand
{
    public string Name => "List-Command";
    public string Description => "Lists active and disabled commands.";
    public string Usage => "Usage: List-Command";

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        await context.Output.WriteLineAsync("Active commands:");
        var groupedCommands = context.Commands
            .OrderBy(command => CommandCategoryResolver.IsPluginCategory(command.GetCategory()) ? 1 : 0)
            .ThenBy(command => command.GetCategory(), StringComparer.OrdinalIgnoreCase)
            .ThenBy(command => command.Name, StringComparer.OrdinalIgnoreCase)
            .GroupBy(command => command.GetCategory(), StringComparer.OrdinalIgnoreCase);

        var nameColumnWidth = Math.Max(
            "Command".Length,
            context.Commands
                .Select(command => command.Name.Length)
                .DefaultIfEmpty(0)
                .Max());

        foreach (var group in groupedCommands)
        {
            await context.Output.WriteLineAsync($"[{group.Key}] ({group.Count()})");
            foreach (var command in group)
            {
                await context.Output.WriteLineAsync($"- {command.Name.PadRight(nameColumnWidth)}  Active");
            }

            await context.Output.WriteLineAsync();
        }

        if (context.Configuration.DisabledCommands.Count == 0)
        {
            await context.Output.WriteLineAsync("Disabled commands: <none>");
            return 0;
        }

        await context.Output.WriteLineAsync("Disabled commands:");
        foreach (var commandName in context.Configuration.DisabledCommands.OrderBy(name => name, StringComparer.OrdinalIgnoreCase))
        {
            await context.Output.WriteLineAsync($"- {commandName.PadRight(nameColumnWidth)}  Disabled");
        }

        return 0;
    }
}
