using DataverseTools.Core.Data;
using DataverseTools.Core.Excel;
using DataverseTools.Core.Import;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk;

namespace DataverseTools.Plugin.Sample.Commands.Import;

public sealed class ImportAccountsFromExcelCommand : DataverseExcelImportCommandBase
{
    public override string Name => "Import-AccountsFromExcel";
    public override string Description => "Imports account rows from an Excel workbook (.xlsx) into Dataverse.";
    protected override string NoRowsMessage => "No account rows found in worksheet.";

    protected override Task ValidateDocumentAsync(ExcelDocument excelDocument, CommandContext context, CancellationToken cancellationToken)
    {
        DataverseImportValidation.EnsureRequiredColumns(
            excelDocument.HasHeader,
            excelDocument.Headers,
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
