using System.Xml.Linq;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace DataverseTools.Core.Dataverse;

public sealed class DataverseOrganizationSettingsOperations : IOrganizationSettingsOperations
{
    private const string OrganizationEntityName = "organization";
    private const string OrganizationIdAttribute = "organizationid";
    private const string OrgDbOrgSettingsAttribute = "orgdborgsettings";

    public Task<IReadOnlyCollection<OrganizationSettingEntry>> ListSettingsAsync(ServiceClient connection, CancellationToken cancellationToken)
    {
        var organization = GetOrganizationRecord(connection, OrgDbOrgSettingsAttribute);
        var settings = ParseOrgSettings(organization.GetAttributeValue<string>(OrgDbOrgSettingsAttribute))
            .Elements()
            .Select(element => new OrganizationSettingEntry(element.Name.LocalName, element.Value))
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return Task.FromResult<IReadOnlyCollection<OrganizationSettingEntry>>(settings);
    }

    public Task<OrganizationSettingEntry?> GetSettingAsync(ServiceClient connection, string settingName, CancellationToken cancellationToken)
    {
        var organization = GetOrganizationRecord(connection, OrgDbOrgSettingsAttribute);
        var root = ParseOrgSettings(organization.GetAttributeValue<string>(OrgDbOrgSettingsAttribute));
        var setting = root
            .Elements()
            .FirstOrDefault(element => element.Name.LocalName.Equals(settingName, StringComparison.OrdinalIgnoreCase));

        return Task.FromResult(setting is null
            ? null
            : new OrganizationSettingEntry(setting.Name.LocalName, setting.Value));
    }

    public Task<OrganizationSettingEntry> UpsertSettingAsync(ServiceClient connection, string settingName, string settingValue, CancellationToken cancellationToken)
    {
        var organization = GetOrganizationRecord(connection, OrganizationIdAttribute, OrgDbOrgSettingsAttribute);
        var organizationId = organization.GetAttributeValue<Guid>(OrganizationIdAttribute);
        var root = ParseOrgSettings(organization.GetAttributeValue<string>(OrgDbOrgSettingsAttribute));
        var setting = root
            .Elements()
            .FirstOrDefault(element => element.Name.LocalName.Equals(settingName, StringComparison.OrdinalIgnoreCase));

        if (setting is null)
        {
            root.Add(new XElement(settingName, settingValue));
        }
        else
        {
            setting.Value = settingValue;
        }

        var updated = new Entity(OrganizationEntityName, organizationId)
        {
            [OrgDbOrgSettingsAttribute] = root.ToString(SaveOptions.DisableFormatting)
        };
        connection.Update(updated);

        return Task.FromResult(new OrganizationSettingEntry(settingName, settingValue));
    }

    private static Entity GetOrganizationRecord(ServiceClient connection, params string[] columns)
    {
        var query = new QueryExpression(OrganizationEntityName)
        {
            ColumnSet = new ColumnSet(columns),
            TopCount = 1
        };

        var organization = connection.RetrieveMultiple(query).Entities.FirstOrDefault();
        if (organization is null)
        {
            throw new InvalidOperationException("No organization record was returned by Dataverse.");
        }

        return organization;
    }

    private static XElement ParseOrgSettings(string? rawXml)
    {
        if (string.IsNullOrWhiteSpace(rawXml))
        {
            return new XElement("OrgSettings");
        }

        var document = XDocument.Parse(rawXml);
        var root = document.Root;
        if (root is null)
        {
            throw new InvalidOperationException("OrgDBOrgSettings XML is missing a root element.");
        }

        if (!root.Name.LocalName.Equals("OrgSettings", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Unexpected OrgDBOrgSettings root element '{root.Name.LocalName}'.");
        }

        return root;
    }
}
