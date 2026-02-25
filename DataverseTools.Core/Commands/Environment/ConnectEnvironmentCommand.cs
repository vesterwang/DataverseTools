using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Runtime;
using Microsoft.Crm.Sdk.Messages;

namespace DataverseTools.Core.Commands.Environment;

public sealed class ConnectEnvironmentCommand : IToolCommand
{
    public string Name => "Connect-Environment";
    public string Description => "Connects to active environment and validates authentication.";
    public string Usage => "Usage: Connect-Environment";

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        var connection = await context.GetOrCreateConnectionAsync(cancellationToken);
        var response = await Task
            .Run(() => (WhoAmIResponse)connection.Execute(new WhoAmIRequest()), CancellationToken.None)
            .WaitAsync(cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        var environment = context.GetRequiredActiveEnvironment();
        await context.Output.WriteLineAsync($"Connected to: {environment.Name} ({environment.GetDisplayUrl()})");
        await context.Output.WriteLineAsync($"UserId: {response.UserId}");
        await context.Output.WriteLineAsync($"OrganizationId: {response.OrganizationId}");
        return 0;
    }
}
