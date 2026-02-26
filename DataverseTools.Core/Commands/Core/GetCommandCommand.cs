using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Core;

public sealed class GetCommandCommand : IToolCommand
{
    public string Name => "Get-Command";
    public string Description => "Lists all available commands.";
    public string Usage => "Usage: Get-Command [-Category <name>]";
    public bool RequiresActiveEnvironment => false;

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        var categoryFilter = arguments.TryGetValue<string>(out var requestedCategory, "Category")
            ? requestedCategory
            : null;

        var filteredCommands = string.IsNullOrWhiteSpace(categoryFilter)
            ? context.Commands
            : context.Commands.Where(command =>
                command.GetCategory().Equals(categoryFilter, StringComparison.OrdinalIgnoreCase));

        var groupedCommands = filteredCommands
            .OrderBy(command => CommandCategoryResolver.IsPluginCategory(command.GetCategory()) ? 1 : 0)
            .ThenBy(command => command.GetCategory(), StringComparer.OrdinalIgnoreCase)
            .ThenBy(command => command.Name, StringComparer.OrdinalIgnoreCase)
            .GroupBy(command => command.GetCategory(), StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (groupedCommands.Length == 0)
        {
            await context.Output.WriteLineAsync($"No commands found for category '{categoryFilter}'.");
            return 0;
        }

        var nameColumnWidth = Math.Max(
            "Command".Length,
            groupedCommands
                .SelectMany(group => group)
                .Select(command => command.Name.Length)
                .DefaultIfEmpty(0)
                .Max());

        var totalCommands = groupedCommands.Sum(group => group.Count());
        await context.Output.WriteLineAsync($"Commands: {totalCommands}");
        await context.Output.WriteLineAsync();

        foreach (var group in groupedCommands)
        {
            await context.Output.WriteLineAsync($"[{group.Key}] ({group.Count()})");
            foreach (var command in group)
            {
                await context.Output.WriteLineAsync($"{command.Name.PadRight(nameColumnWidth)}  {command.Description}");
            }

            await context.Output.WriteLineAsync();
        }

        return 0;
    }
}
