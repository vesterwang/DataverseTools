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
                EarlyBoundToolPath = @"C:\\tools\\CrmSvcUtil.exe",
                Environments =
                [
                    new EnvironmentDefinition
                    {
                        Name = "dev",
                        ConnectionString = "AuthType=OAuth;Url=https://org.crm.dynamics.com;"
                    }
                ]
            };

            await store.SaveAsync(expected, CancellationToken.None);
            var actual = await store.LoadAsync(CancellationToken.None);

            Assert.Single(actual.Environments);
            Assert.Equal("dev", actual.Environments[0].Name);
            Assert.Equal("https://org.crm.dynamics.com", actual.Environments[0].GetUrl());
            Assert.Equal(expected.Environments[0].ConnectionString, actual.Environments[0].ConnectionString);
            Assert.Equal(expected.EarlyBoundToolPath, actual.EarlyBoundToolPath);
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task SaveAsync_OmitsNullAndDefaultFields()
    {
        var tempDirectory = Path.Combine(Path.GetTempPath(), $"dvt-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDirectory);
        try
        {
            var configPath = Path.Combine(tempDirectory, "dataverse.tools.json");
            var store = new JsonConfigurationStore(configPath);
            var configuration = new ToolsConfiguration
            {
                Environments =
                [
                    new EnvironmentDefinition
                    {
                        Name = "dev",
                        ConnectionString = "AuthType=OAuth;Url=https://org.crm.dynamics.com;ClientId=app;RedirectUri=http://localhost;"
                    }
                ],
                ActiveEnvironmentName = "dev"
            };

            await store.SaveAsync(configuration, CancellationToken.None);

            var content = await File.ReadAllTextAsync(configPath, CancellationToken.None);
            Assert.DoesNotContain("\"authType\"", content, StringComparison.Ordinal);
            Assert.DoesNotContain("\"clientSecret\"", content, StringComparison.Ordinal);
            Assert.DoesNotContain("\"disabledCommands\"", content, StringComparison.Ordinal);
            Assert.DoesNotContain("\"scheduledTasks\"", content, StringComparison.Ordinal);
            Assert.DoesNotContain("\"earlyBoundToolPath\"", content, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }
}
