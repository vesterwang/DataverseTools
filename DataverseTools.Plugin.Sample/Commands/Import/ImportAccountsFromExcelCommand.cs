using DataverseTools.Core.Data;
using DataverseTools.Core.Excel;
using DataverseTools.Core.Import;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;

namespace DataverseTools.Plugin.Sample.Commands.Import;

public sealed class ImportAccountsFromExcelCommand : DataverseExcelImportCommandBase
{
    private bool useUpsertByAccountNumber = true;

    public override string Name => "Import-AccountsFromExcel";
    public override string Description => "Imports account rows from an Excel workbook (.xlsx) into Dataverse.";
    public override string Usage => $"{base.Usage} [-UseUpsert <true|false>]";
    protected override string NoRowsMessage => "No account rows found in worksheet.";

    [CommandArgument("UseUpsert", ValueType = typeof(bool))]
    public override Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        useUpsertByAccountNumber = !arguments.TryGetValue<bool>(out var parsedUseUpsert, "UseUpsert") || parsedUseUpsert;
        return ExecuteImportAsync(context, arguments, cancellationToken);
    }

    protected override Task ValidateDocumentAsync(ExcelDocument excelDocument, CommandContext context, CancellationToken cancellationToken)
    {
        DataverseImportValidation.EnsureRequiredColumns(
            excelDocument.HasHeader,
            excelDocument.Headers,
            ["name"]);

        return Task.CompletedTask;
    }

    protected override Task<Entity> MapRowToEntityAsync(DataverseTools.Core.Data.ListRow row, bool hasHeader, ServiceClient serviceClient, CancellationToken cancellationToken)
    {
        string? name;
        string? accountNumber;
        string? telephone;
        string? email;
        string? website;
        string? description;

        if (hasHeader)
        {
            name = row.Get<string>("name");
            accountNumber = row.Get<string>("accountnumber");
            telephone = row.Get<string>("telephone1");
            email = row.Get<string>("emailaddress1");
            website = row.Get<string>("websiteurl");
            description = row.Get<string>("description");
        }
        else
        {
            name = row.Get<string>(0);
            accountNumber = row.Get<string>(1);
            telephone = row.Get<string>(2);
            email = row.Get<string>(3);
            website = row.Get<string>(4);
            description = row.Get<string>(5);
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("Required account name value is missing.");
        }

        var account = new Entity("account")
        {
            ["name"] = name
        };

        AddIfValue(account, "accountnumber", accountNumber);
        AddIfValue(account, "telephone1", telephone);
        AddIfValue(account, "emailaddress1", email);
        AddIfValue(account, "websiteurl", website);
        AddIfValue(account, "description", description);

        // Early-bound mapping example (requires generated Account type + referenced early-bound assembly):
        // var earlyBoundAccount = new Account
        // {
        //     Name = name,
        //     AccountNumber = accountNumber,
        //     Telephone1 = telephone,
        //     EMailAddress1 = email,
        //     WebSiteURL = website,
        //     Description = description
        // };
        // return Task.FromResult<Entity>(earlyBoundAccount);

        return Task.FromResult(account);
    }

    protected override OrganizationRequest BuildImportRequest(Entity entity, ServiceClient serviceClient, ListRow row)
    {
        if (!useUpsertByAccountNumber)
        {
            return new CreateRequest
            {
                Target = entity
            };
        }

        var accountNumber = entity.GetAttributeValue<string>("accountnumber");
        if (string.IsNullOrWhiteSpace(accountNumber))
        {
            return new CreateRequest
            {
                Target = entity
            };
        }

        // Batch-friendly upsert using accountnumber as key.
        var attributes = new AttributeCollection();
        foreach (var attribute in entity.Attributes)
        {
            attributes[attribute.Key] = attribute.Value;
        }

        return new UpsertRequest
        {
            Target = new Entity(entity.LogicalName)
            {
                Attributes = attributes,
                KeyAttributes = new KeyAttributeCollection
                {
                    ["accountnumber"] = accountNumber
                }
            }
        };
    }

    private static void AddIfValue(Entity entity, string attribute, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            entity[attribute] = value;
        }
    }
}
