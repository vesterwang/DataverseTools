using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Environment;

public sealed class UseEnvironmentCommand : IToolCommand
{
    public string Name => "Use-Environment";
    public string Description => "Sets active environment and saves it as default.";

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetValue("Name", out var name) || string.IsNullOrWhiteSpace(name))
        {
            await context.Output.WriteLineAsync("Usage: Use-Environment -Name <name>");
            return 1;
        }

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
