using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Environment;

public sealed class UseEnvironmentCommand : IToolCommand
{
    public string Name => "Use-Environment";
    public string Description => "Sets active environment and saves it as default.";
    public string Usage => "Usage: Use-Environment -Name <name>";
    public bool RequiresActiveEnvironment => false;

    [CommandArgument("Name", Required = true)]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var name, "Name");

        var exists = context.Configuration.Environments.Any(env => env.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (!exists)
        {
            await context.Output.WriteLineAsync($"Environment '{name}' not found.");
            return 1;
        }

        context.Session.UseEnvironment(name);
        context.Configuration.ActiveEnvironmentName = name;
        await context.ConfigurationStore.SaveAsync(context.Configuration, cancellationToken);
        context.InvalidateConnection();
        await context.Output.WriteLineAsync($"Active environment: {name}");
        return 0;
    }
}
