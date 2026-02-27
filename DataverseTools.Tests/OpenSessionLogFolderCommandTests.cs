using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands.Core;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Tests;

public class OpenSessionLogFolderCommandTests
{
    [Fact]
    public async Task OpenSessionLogFolder_Success_OpensLogsFolder()
    {
        var output = new StringWriter();
        var logsPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(logsPath);
        var locator = new FakeLogFolderLocator(logsPath);
        var opener = new FakeFileOpener();
        var command = new OpenSessionLogFolderCommand(locator, opener);
        var runtime = CreateRuntime(output, command);

        try
        {
            var exitCode = await runtime.ExecuteAsync("Open-SessionLogFolder", CancellationToken.None);

            Assert.Equal(0, exitCode);
            Assert.Equal(logsPath, opener.OpenedPath);
            Assert.Contains("Opened session logs folder:", output.ToString());
        }
        finally
        {
            Directory.Delete(logsPath, recursive: true);
        }
    }

    [Fact]
    public async Task OpenSessionLogFolder_WithUnexpectedArgument_ReturnsUsageError()
    {
        var output = new StringWriter();
        var command = new OpenSessionLogFolderCommand(new FakeLogFolderLocator("logs"), new FakeFileOpener());
        var runtime = CreateRuntime(output, command);

        var exitCode = await runtime.ExecuteAsync("Open-SessionLogFolder -Name invalid", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Open-SessionLogFolder", output.ToString());
    }

    [Fact]
    public async Task OpenSessionLogFolder_Failure_WhenFolderMissing_ReturnsOne()
    {
        var output = new StringWriter();
        var missingPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var command = new OpenSessionLogFolderCommand(new FakeLogFolderLocator(missingPath), new FakeFileOpener());
        var runtime = CreateRuntime(output, command);

        var exitCode = await runtime.ExecuteAsync("Open-SessionLogFolder", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Session logs folder was not found", output.ToString());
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

    private sealed class FakeLogFolderLocator(string logsDirectoryPath) : OpenSessionLogFolderCommand.ILogFolderLocator
    {
        public string GetLogsDirectoryPath()
        {
            return logsDirectoryPath;
        }
    }

    private sealed class FakeFileOpener : OpenSessionLogFolderCommand.IFileOpener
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
