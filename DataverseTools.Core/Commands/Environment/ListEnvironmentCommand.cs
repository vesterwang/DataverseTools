using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Environment;

public sealed class ListEnvironmentCommand : IToolCommand
{
    public string Name => "List-Environment";
    public string Description => "Lists configured Dataverse environments.";
    public string Usage => "Usage: List-Environment";
    public bool RequiresActiveEnvironment => false;

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        if (context.Configuration.Environments.Count == 0)
        {
            await context.Output.WriteLineAsync("No environments configured. Use Add-Environment.");
            return 0;
        }

        foreach (var environment in context.Configuration.Environments)
        {
            var marker = string.Equals(environment.Name, context.Session.ActiveEnvironmentName, StringComparison.OrdinalIgnoreCase)
                ? "*"
                : " ";
            await context.Output.WriteLineAsync($"{marker} {environment.Name} - {environment.GetDisplayUrl()}");
        }

        return 0;
    }
}
