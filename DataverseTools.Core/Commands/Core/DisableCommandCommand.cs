using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Core;

public sealed class DisableCommandCommand : IToolCommand, IArgumentValueCompletionProvider
{
    private static readonly HashSet<string> ProtectedCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "List-Command",
        "Disable-Command",
        "Enable-Command",
        "Add-Environment",
        "Connect-Environment",
        "Use-Environment",
        "List-Environment"
    };

    public string Name => "Disable-Command";
    public string Description => "Disables a command so it is removed from active command list.";
    public string Usage => "Usage: Disable-Command -Name <Verb-Noun>";
    public bool RequiresActiveEnvironment => false;

    [CommandArgument("Name", Required = true)]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var commandName, "Name");

        if (ProtectedCommands.Contains(commandName))
        {
            await context.Output.WriteLineAsync($"Command '{commandName}' is protected and cannot be disabled.");
            return 1;
        }

        if (context.Configuration.DisabledCommands.Any(name => name.Equals(commandName, StringComparison.OrdinalIgnoreCase)))
        {
            await context.Output.WriteLineAsync($"Command '{commandName}' is already disabled.");
            return 0;
        }

        if (!context.IsCommandRegistered(commandName))
        {
            await context.Output.WriteLineAsync($"Command '{commandName}' was not found in active commands.");
            return 1;
        }

        context.Configuration.DisabledCommands.Add(commandName);
        context.TryUnregisterCommand(commandName);
        await context.ConfigurationStore.SaveAsync(context.Configuration, cancellationToken);
        await context.Output.WriteLineAsync($"Command '{commandName}' disabled.");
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

        return context.Commands
            .Select(command => command.Name)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToArray();
    }
}
