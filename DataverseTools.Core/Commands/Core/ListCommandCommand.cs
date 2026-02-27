using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Core;

public sealed class ListCommandCommand : IToolCommand
    , IArgumentValueCompletionProvider
{
    public string Name => "List-Command";
    public string Description => "Lists commands with optional category/name filters.";
    public string Usage => "Usage: List-Command [-IncludeDisabled <true|false>] [-Category <name>] [-Name <text>]";
    public bool RequiresActiveEnvironment => false;

    [CommandArgument("IncludeDisabled", ValueType = typeof(bool))]
    [CommandArgument("Category")]
    [CommandArgument("Name")]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        var hasCategoryArgument = arguments.ContainsKey("Category");
        arguments.TryGetValue<string>(out var categoryFilter, "Category");
        if (hasCategoryArgument && (string.IsNullOrWhiteSpace(categoryFilter) || string.Equals(categoryFilter, "true", StringComparison.OrdinalIgnoreCase)))
        {
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        var hasNameArgument = arguments.ContainsKey("Name");
        arguments.TryGetValue<string>(out var nameFilter, "Name");
        if (hasNameArgument && (string.IsNullOrWhiteSpace(nameFilter) || string.Equals(nameFilter, "true", StringComparison.OrdinalIgnoreCase)))
        {
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        var includeDisabled = false;
        arguments.TryGetValue<bool>(out includeDisabled, "IncludeDisabled");

        var activeCommandNames = new HashSet<string>(
            context.Commands.Select(command => command.Name),
            StringComparer.OrdinalIgnoreCase);

        var commandRows = context.AllCommands
            .Where(command => includeDisabled || activeCommandNames.Contains(command.Name))
            .Where(command => string.IsNullOrWhiteSpace(categoryFilter)
                || command.GetCategory().Equals(categoryFilter, StringComparison.OrdinalIgnoreCase))
            .Where(command => string.IsNullOrWhiteSpace(nameFilter)
                || command.Name.Contains(nameFilter, StringComparison.OrdinalIgnoreCase))
            .Select(command => new
            {
                Command = command,
                IsDisabled = !activeCommandNames.Contains(command.Name)
            })
            .OrderBy(row => CommandCategoryResolver.IsPluginCategory(row.Command.GetCategory()) ? 1 : 0)
            .ThenBy(row => row.Command.GetCategory(), StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Command.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        await context.Output.WriteLineAsync("Commands:");
        var groupedCommands = commandRows
            .GroupBy(row => row.Command.GetCategory(), StringComparer.OrdinalIgnoreCase);

        var hasCommands = false;
        foreach (var group in groupedCommands)
        {
            hasCommands = true;
            await context.Output.WriteLineAsync($"[{group.Key}] ({group.Count()})");
            foreach (var row in group)
            {
                var displayName = row.IsDisabled ? ApplyStrikeThrough(row.Command.Name) : row.Command.Name;
                await context.Output.WriteLineAsync($"- {displayName} - {row.Command.Description}");
            }

            await context.Output.WriteLineAsync();
        }

        if (!hasCommands)
        {
            await context.Output.WriteLineAsync("<none>");
            await context.Output.WriteLineAsync();
        }

        return 0;
    }

    private static string ApplyStrikeThrough(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }
        
        return $"\u001b[9m{value}\u001b[0m";
    }

    public IEnumerable<string> GetArgumentValueSuggestions(
        CommandContext context,
        string argumentName,
        IReadOnlyDictionary<string, string> assignedArguments,
        string? prefix)
    {
        _ = assignedArguments;
        _ = prefix;

        if (!argumentName.Equals("Category", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        return context.AllCommands
            .Select(command => command.GetCategory())
            .Where(category => !string.IsNullOrWhiteSpace(category))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
