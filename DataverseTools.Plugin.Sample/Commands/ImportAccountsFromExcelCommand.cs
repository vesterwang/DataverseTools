using DataverseTools.Core.Excel;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace DataverseTools.Plugin.Sample.Commands;

public sealed class ImportAccountsFromExcelCommand : DataverseExcelImportCommandBase
{
    public override string Name => "Import-AccountsFromExcel";
    public override string Description => "Imports account rows from an Excel workbook (.xlsx) into Dataverse.";
    public override string Category => "Plugin";
    protected override string NoRowsMessage => "No account rows found in worksheet.";

    protected override Task ValidateDocumentAsync(ExcelDocument excelDocument, CommandContext context, CancellationToken cancellationToken)
    {
        if (!excelDocument.HasHeader)
        {
            return Task.CompletedTask;
        }

        var hasNameColumn = excelDocument.Headers
            .Any(header => header.Equals("name", StringComparison.OrdinalIgnoreCase));

        if (!hasNameColumn)
        {
            throw new InvalidOperationException("Missing required worksheet column: name");
        }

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

    protected override Task ImportEntityAsync(Entity entity, ServiceClient serviceClient, CancellationToken cancellationToken)
    {
        // Early-bound upsert example (requires generated CrmServiceContext + Account types):
        // var context = new CrmServiceContext(serviceClient);
        // var account = (Account)entity;
        // if (!string.IsNullOrWhiteSpace(account.AccountNumber))
        // {
        //     var existing = context.AccountSet.FirstOrDefault(a => a.AccountNumber == account.AccountNumber);
        //     if (existing is not null)
        //     {
        //         account.Id = existing.Id;
        //         serviceClient.Update(account);
        //         return Task.CompletedTask;
        //     }
        // }
        // serviceClient.Create(account);
        // return Task.CompletedTask;

        var accountNumber = entity.GetAttributeValue<string>("accountnumber");
        if (string.IsNullOrWhiteSpace(accountNumber))
        {
            serviceClient.Create(entity);
            return Task.CompletedTask;
        }

        var query = new QueryExpression("account")
        {
            ColumnSet = new ColumnSet("accountid"),
            TopCount = 1
        };
        query.Criteria.AddCondition("accountnumber", ConditionOperator.Equal, accountNumber);

        var existing = serviceClient.RetrieveMultiple(query)
            .Entities
            .FirstOrDefault();

        if (existing is null)
        {
            serviceClient.Create(entity);
            return Task.CompletedTask;
        }

        entity.Id = existing.Id;
        serviceClient.Update(entity);
        return Task.CompletedTask;
    }

    private static void AddIfValue(Entity entity, string attribute, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            entity[attribute] = value;
        }
    }
}
