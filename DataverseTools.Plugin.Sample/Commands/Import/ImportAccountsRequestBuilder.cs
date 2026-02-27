using DataverseTools.Core.Data;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;

namespace DataverseTools.Plugin.Sample.Commands.Import;

internal static class ImportAccountsRequestBuilder
{
    public static readonly string[] RequiredHeaders = ["name", "accountnumber"];

    public static OrganizationRequest? BuildRequest(ListRow row, bool hasHeader)
    {
        if (row.Values.All(string.IsNullOrWhiteSpace))
        {
            return null;
        }

        var name = hasHeader ? row.Get<string>("name") : row.Get<string>(0);
        var accountNumber = hasHeader ? row.Get<string>("accountnumber") : row.Get<string>(1);
        var telephone = hasHeader ? row.Get<string>("telephone1") : row.Get<string>(2);
        var email = hasHeader ? row.Get<string>("emailaddress1") : row.Get<string>(3);
        var website = hasHeader ? row.Get<string>("websiteurl") : row.Get<string>(4);
        var description = hasHeader ? row.Get<string>("description") : row.Get<string>(5);

        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(accountNumber))
        {
            return null;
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

        var attributes = new AttributeCollection();
        foreach (var attribute in account.Attributes)
        {
            attributes[attribute.Key] = attribute.Value;
        }

        return new UpsertRequest
        {
            Target = new Entity(account.LogicalName)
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
