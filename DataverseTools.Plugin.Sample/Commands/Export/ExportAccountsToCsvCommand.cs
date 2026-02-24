using DataverseTools.Core.Csv;
using DataverseTools.Core.Runtime;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Client;

namespace DataverseTools.Plugin.Sample.Commands.Export;

public sealed class ExportAccountsToCsvCommand : DataverseCsvExportCommandBase
{
    private bool includeDescription;

    public override string Name => "Export-AccountsToCsv";
    public override string Description => "Queries active accounts with LINQ and exports results to a CSV file.";
    public override string Usage => $"{base.Usage} [-IncludeDescription <true|false>]";
    protected override string NoRowsMessage => "No account rows returned from query.";

    [CommandArgument("IncludeDescription", ValueType = typeof(bool))]
    public override Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        includeDescription = arguments.TryGetValue<bool>(out var parsedIncludeDescription, "IncludeDescription")
            && parsedIncludeDescription;

        return ExecuteExportAsync(context, arguments, cancellationToken);
    }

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
            .Select(account =>
            {
                var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                {
                    ["name"] = account.GetAttributeValue<string>("name"),
                    ["accountnumber"] = account.GetAttributeValue<string>("accountnumber"),
                    ["telephone1"] = account.GetAttributeValue<string>("telephone1")
                };

                if (includeDescription)
                {
                    row["description"] = account.GetAttributeValue<string>("description");
                }

                return (object?)row;
            })
            .ToArray();
    }
}