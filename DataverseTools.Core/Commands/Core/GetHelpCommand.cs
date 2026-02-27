using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Core;

public sealed class GetHelpCommand : IToolCommand, IArgumentValueCompletionProvider
{
    public string Name => "Get-Help";
    public IReadOnlyList<string> Aliases => ["Help", "?"];
    public string Description => "Shows usage and description for a command.";
    public string Usage => "Usage: Get-Help[Help | ?] -Name <Verb-Noun>";    
    public bool RequiresActiveEnvironment => false;

    [CommandArgument("Name", Required = true)]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var commandName, "Name");

        var command = context.Commands.FirstOrDefault(candidate =>
            candidate.Name.Equals(commandName, StringComparison.OrdinalIgnoreCase)
            || candidate.Aliases.Any(alias => alias.Equals(commandName, StringComparison.OrdinalIgnoreCase)));

        if (command is null)
        {
            await context.Output.WriteLineAsync($"Command '{commandName}' not found. Run List-Command to list available commands.");
            return 1;
        }

        await context.Output.WriteLineAsync($"Name: {command.Name}");
        await context.Output.WriteLineAsync($"Category: {command.GetCategory()}");
        await context.Output.WriteLineAsync($"Description: {command.Description}");
        if (command.Aliases.Count > 0)
        {
            await context.Output.WriteLineAsync($"Aliases: {string.Join(", ", command.Aliases)}");
        }

        await context.Output.WriteLineAsync(command.Usage);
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

        if (!argumentName.Equals("Name", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        return context.AllCommands
            .Select(command => command.Name)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToArray();
    }
}
