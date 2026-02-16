using DataverseTools.Core.Csv;
using DataverseTools.Core.Runtime;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Client;

namespace DataverseTools.Plugin.Sample.Commands.Export;

public sealed class ExportAccountsToCsvCommand : DataverseCsvExportCommandBase
{
    public override string Name => "Export-AccountsToCsv";
    public override string Description => "Queries active accounts with LINQ and exports results to a CSV file.";
    protected override string NoRowsMessage => "No account rows returned from query.";

    protected override async Task<IReadOnlyList<object?>> GetRowsAsync(
        CommandContext context,
        IReadOnlyDictionary<string, string> arguments,
        CancellationToken cancellationToken)
    {
        context.GetRequiredActiveEnvironment();

        var serviceClient = await context.GetOrCreateConnectionAsync(cancellationToken);
        var serviceContext = new OrganizationServiceContext(serviceClient);

        var activeAccounts =
            (from account in serviceContext.CreateQuery("account")
             where account["statecode"] != null
                   && account["statecode"].Equals(new OptionSetValue(0))
             select account)
            .ToArray();

        return activeAccounts
            .Select(account => (object?)new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["name"] = account.GetAttributeValue<string>("name"),
                ["accountnumber"] = account.GetAttributeValue<string>("accountnumber"),
                ["telephone1"] = account.GetAttributeValue<string>("telephone1")
            })
            .ToArray();
    }
}