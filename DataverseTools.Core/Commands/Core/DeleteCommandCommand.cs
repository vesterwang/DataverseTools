using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Core;

public sealed class DeleteCommandCommand : IToolCommand
{
    private static readonly HashSet<string> ProtectedCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "Get-Command",
        "List-Command",
        "Query-Command",
        "Delete-Command",
        "Add-Environment",
        "Connect-Environment",
        "Use-Environment",
        "Get-Environment"
    };

    public string Name => "Delete-Command";
    public string Description => "Disables a command so it is removed from active command list.";
    public string Usage => "Usage: Delete-Command -Name <Verb-Noun>";

    [CommandArgument("Name", Required = true)]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var commandName, "Name");

        if (ProtectedCommands.Contains(commandName))
        {
            await context.Output.WriteLineAsync($"Command '{commandName}' is protected and cannot be deleted.");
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
}
