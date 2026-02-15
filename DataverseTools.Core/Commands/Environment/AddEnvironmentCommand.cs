using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Environment;

public sealed class AddEnvironmentCommand : IToolCommand
{
    public string Name => "Add-Environment";
    public string Description => "Adds or updates an environment in local configuration.";
    public string Usage => "Usage: Add-Environment -Name <name> -Url <url> -ConnectionString <value>";

    [CommandArgument("Name", Required = true)]
    [CommandArgument("Url", Required = true)]
    [CommandArgument("ConnectionString", Required = true)]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var name, "Name");

        var incoming = BuildEnvironment(arguments, name);
        var existing = context.Configuration.Environments.FirstOrDefault(env => env.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            context.Configuration.Environments.Add(incoming);
        }
        else
        {
            context.Configuration.Environments.Remove(existing);
            context.Configuration.Environments.Add(incoming);
        }

        await context.ConfigurationStore.SaveAsync(context.Configuration, cancellationToken);
        await context.Output.WriteLineAsync($"Environment '{name}' saved.");
        return 0;
    }

    private static EnvironmentDefinition BuildEnvironment(IReadOnlyDictionary<string, string> arguments, string name)
    {        
        arguments.TryGetValue<string>(out var url, "Url");
        arguments.TryGetValue<string>(out var connectionString, "ConnectionString");

        return new EnvironmentDefinition
        {
            Name = name,
            Url = url,
            ConnectionString = connectionString
        };
    }
}
