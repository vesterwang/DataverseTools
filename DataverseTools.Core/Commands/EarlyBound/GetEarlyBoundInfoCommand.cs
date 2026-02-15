using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.EarlyBound;

public sealed class GetEarlyBoundInfoCommand : IToolCommand
{
    public string Name => "Get-EarlyBoundInfo";
    public string Description => "Shows early-bound context types for active environment.";
    public string Usage => "Usage: Get-EarlyBoundInfo";

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        var environment = context.GetRequiredActiveEnvironment();
        var contextTypes = context.EarlyBoundInspector.GetContextTypes(environment);
        if (contextTypes.Count == 0)
        {
            await context.Output.WriteLineAsync("No early-bound context types found. Set EarlyBoundAssemblyPath/EarlyBoundNamespace for the environment.");
            return 0;
        }

        await context.Output.WriteLineAsync($"Early-bound context types in '{environment.Name}':");
        foreach (var type in contextTypes)
        {
            await context.Output.WriteLineAsync($"- {type.FullName}");
        }

        return 0;
    }
}
