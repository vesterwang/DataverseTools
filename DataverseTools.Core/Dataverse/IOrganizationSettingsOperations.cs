using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Core.Dataverse;

public interface IOrganizationSettingsOperations
{
    Task<IReadOnlyCollection<OrganizationSettingEntry>> ListSettingsAsync(ServiceClient connection, CancellationToken cancellationToken);
    Task<OrganizationSettingEntry?> GetSettingAsync(ServiceClient connection, string settingName, CancellationToken cancellationToken);
    Task<OrganizationSettingEntry> UpsertSettingAsync(ServiceClient connection, string settingName, string settingValue, CancellationToken cancellationToken);
}
