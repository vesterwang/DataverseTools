using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Core;

public sealed class EnableCommandCommand : IToolCommand, IArgumentValueCompletionProvider
{
    public string Name => "Enable-Command";
    public string Description => "Enables a previously disabled command.";
    public string Usage => "Usage: Enable-Command -Name <Verb-Noun>";
    public bool RequiresActiveEnvironment => false;

    [CommandArgument("Name", Required = true)]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var commandName, "Name");

        var disabledCommandName = context.Configuration.DisabledCommands.FirstOrDefault(name =>
            name.Equals(commandName, StringComparison.OrdinalIgnoreCase));

        if (disabledCommandName is null)
        {
            await context.Output.WriteLineAsync($"Command '{commandName}' is not disabled.");
            return 1;
        }

        context.Configuration.DisabledCommands.Remove(disabledCommandName);
        if (!context.TryRegisterCommand(disabledCommandName))
        {
            context.Configuration.DisabledCommands.Add(disabledCommandName);
            await context.Output.WriteLineAsync($"Command '{disabledCommandName}' cannot be enabled because it is not available.");
            return 1;
        }

        await context.ConfigurationStore.SaveAsync(context.Configuration, cancellationToken);
        await context.Output.WriteLineAsync($"Command '{disabledCommandName}' enabled.");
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

        return context.Configuration.DisabledCommands
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToArray();
    }
}
