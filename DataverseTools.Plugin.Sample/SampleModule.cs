using DataverseTools.Core.Runtime;
using DataverseTools.Plugin.Sample.Commands;
using Microsoft.Crm.Sdk.Messages;

namespace DataverseTools.Plugin.Sample;

public sealed class SampleModule : IToolModule
{
    public IEnumerable<IToolCommand> GetCommands()
    {
        yield return new GetWhoAmICommand();
        yield return new ImportAccountsFromCsvCommand();
        yield return new ImportAccountsFromExcelCommand();
    }

    private sealed class GetWhoAmICommand : IToolCommand
    {
        public string Name => "Get-WhoAmI";
        public string Description => "Runs a basic WhoAmI query against the active environment.";
        public string Category => "Plugin";

        public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            var serviceClient = await context.GetOrCreateConnectionAsync(cancellationToken);
            var response = (WhoAmIResponse)serviceClient.Execute(new WhoAmIRequest());
            await context.Output.WriteLineAsync($"UserId: {response.UserId}");
            await context.Output.WriteLineAsync($"BusinessUnitId: {response.BusinessUnitId}");
            await context.Output.WriteLineAsync($"OrganizationId: {response.OrganizationId}");
            return 0;
        }
    }
}
