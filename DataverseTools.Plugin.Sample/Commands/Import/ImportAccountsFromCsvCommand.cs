using DataverseTools.Core.Csv;
using DataverseTools.Core.Data;
using DataverseTools.Core.Import;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk;

namespace DataverseTools.Plugin.Sample.Commands.Import;

public sealed class ImportAccountsFromCsvCommand : DataverseCsvImportCommandBase
{
    public override string Name => "Import-AccountsFromCsv";
    public override string Description => "Imports account rows from a CSV file into Dataverse.";
    protected override string NoRowsMessage => "No account rows found in CSV.";

    protected override Task ValidateDocumentAsync(CsvDocument csvDocument, CommandContext context, CancellationToken cancellationToken)
    {
        DataverseImportValidation.EnsureRequiredColumns(
            csvDocument.HasHeader,
            csvDocument.Headers,
            ImportAccountsRequestBuilder.RequiredHeaders);

        return Task.CompletedTask;
    }

    protected override Task<OrganizationRequest?> BuildImportRequestAsync(
        ListRow row,
        bool hasHeader,
        ServiceClient serviceClient,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(ImportAccountsRequestBuilder.BuildRequest(row, hasHeader));
    }
}
