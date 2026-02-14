using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Configuration;

namespace DataverseTools.Tests;

public class JsonConfigurationStoreTests
{
    [Fact]
    public async Task LoadAsync_WhenFileMissing_CreatesDefaultConfigFile()
    {
        var tempDirectory = Path.Combine(Path.GetTempPath(), $"dvt-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDirectory);
        try
        {
            var configPath = Path.Combine(tempDirectory, "dataverse.tools.json");
            var store = new JsonConfigurationStore(configPath);

            var configuration = await store.LoadAsync(CancellationToken.None);

            Assert.NotNull(configuration);
            Assert.Empty(configuration.Environments);
            Assert.True(File.Exists(configPath));
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task SaveAndLoad_RoundTripsEnvironmentData()
    {
        var tempDirectory = Path.Combine(Path.GetTempPath(), $"dvt-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDirectory);
        try
        {
            var configPath = Path.Combine(tempDirectory, "dataverse.tools.json");
            var store = new JsonConfigurationStore(configPath);
            var expected = new ToolsConfiguration
            {
                Environments =
                [
                    new EnvironmentDefinition
                    {
                        Name = "dev",
                        Url = "https://org.crm.dynamics.com",
                        ConnectionString = "AuthType=OAuth;Url=https://org.crm.dynamics.com;"
                    }
                ]
            };

            await store.SaveAsync(expected, CancellationToken.None);
            var actual = await store.LoadAsync(CancellationToken.None);

            Assert.Single(actual.Environments);
            Assert.Equal("dev", actual.Environments[0].Name);
            Assert.Equal("https://org.crm.dynamics.com", actual.Environments[0].Url);
            Assert.Equal(expected.Environments[0].ConnectionString, actual.Environments[0].ConnectionString);
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }
}
