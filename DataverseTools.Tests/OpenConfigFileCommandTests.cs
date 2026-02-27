using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands.Core;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Tests;

public class OpenConfigFileCommandTests
{
    [Fact]
    public async Task OpenConfigFile_Success_OpensConfigurationFile()
    {
        var output = new StringWriter();
        var configPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(configPath, "{}");
        var locator = new FakeConfigFileLocator(configPath);
        var opener = new FakeFileOpener();
        var command = new OpenConfigFileCommand(locator, opener);
        var runtime = CreateRuntime(output, command);

        try
        {
            var exitCode = await runtime.ExecuteAsync("Open-ConfigFile", CancellationToken.None);

            Assert.Equal(0, exitCode);
            Assert.Equal(configPath, opener.OpenedPath);
            Assert.Contains("Opened configuration file:", output.ToString());
        }
        finally
        {
            File.Delete(configPath);
        }
    }

    [Fact]
    public async Task OpenConfigFile_WithUnexpectedArgument_ReturnsUsageError()
    {
        var output = new StringWriter();
        var command = new OpenConfigFileCommand(new FakeConfigFileLocator("dataverse.tools.json"), new FakeFileOpener());
        var runtime = CreateRuntime(output, command);

        var exitCode = await runtime.ExecuteAsync("Open-ConfigFile -Name invalid", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Open-ConfigFile", output.ToString());
    }

    [Fact]
    public async Task OpenConfigFile_Failure_WhenFileMissing_ReturnsOne()
    {
        var output = new StringWriter();
        var missingPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        var command = new OpenConfigFileCommand(new FakeConfigFileLocator(missingPath), new FakeFileOpener());
        var runtime = CreateRuntime(output, command);

        var exitCode = await runtime.ExecuteAsync("Open-ConfigFile", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Configuration file was not found", output.ToString());
    }

    private static CommandRuntime CreateRuntime(TextWriter output, IToolCommand command)
    {
        var configuration = new ToolsConfiguration();
        var session = new EnvironmentSession();

        var runtime = new CommandRuntime(
            session,
            configuration,
            new InMemoryConfigurationStore(configuration),
            new FakeConnectionFactory(),
            new EarlyBoundInspector(),
            output);

        runtime.RegisterModule(new SingleCommandModule(command));
        return runtime;
    }

    private sealed class FakeConfigFileLocator(string configFilePath) : OpenConfigFileCommand.IConfigFileLocator
    {
        public string GetConfigFilePath()
        {
            return configFilePath;
        }
    }

    private sealed class FakeFileOpener : OpenConfigFileCommand.IFileOpener
    {
        public string? OpenedPath { get; private set; }

        public void Open(string path)
        {
            OpenedPath = path;
        }
    }

    private sealed class SingleCommandModule(IToolCommand command) : IToolModule
    {
        public IEnumerable<IToolCommand> GetCommands()
        {
            yield return command;
        }
    }

    private sealed class FakeConnectionFactory : IConnectionFactory
    {
        public Task<ServiceClient> ConnectAsync(EnvironmentDefinition environment, CancellationToken cancellationToken)
        {
            return Task.FromResult<ServiceClient>(null!);
        }
    }

    private sealed class InMemoryConfigurationStore(ToolsConfiguration configuration) : IConfigurationStore
    {
        public Task<ToolsConfiguration> LoadAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(configuration);
        }

        public Task SaveAsync(ToolsConfiguration configuration, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }
}
