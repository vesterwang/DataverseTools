namespace DataverseTools.Core.Configuration;

public interface IConfigurationStore
{
    Task<ToolsConfiguration> LoadAsync(CancellationToken cancellationToken);
    Task SaveAsync(ToolsConfiguration configuration, CancellationToken cancellationToken);
}
