using DataverseTools.Core.Configuration;

namespace DataverseTools.Tests.TestDoubles;

internal sealed class InMemoryConfigurationStore(ToolsConfiguration configuration) : IConfigurationStore
{
    public int SaveCount { get; private set; }

    public Task<ToolsConfiguration> LoadAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(configuration);
    }

    public Task SaveAsync(ToolsConfiguration configuration, CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}
