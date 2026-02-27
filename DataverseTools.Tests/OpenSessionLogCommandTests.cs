using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands.Core;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Tests;

public class OpenSessionLogCommandTests
{
    [Fact]
    public async Task OpenSessionLog_Success_OpensLatestLogFile()
    {
        var output = new StringWriter();
        var locator = new FakeLogFileLocator
        {
            LatestLogPath = @"D:\Repos\DataverseTools\logs\dataverse-tools-20260101-010101.log"
        };
        var opener = new FakeFileOpener();
        var command = new OpenSessionLogCommand(locator, opener);
        var runtime = CreateRuntime(output, command);

        var exitCode = await runtime.ExecuteAsync("Open-SessionLog", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Equal(locator.LatestLogPath, opener.OpenedPath);
        Assert.Contains("Opened session log:", output.ToString());
    }

    [Fact]
    public async Task OpenSessionLog_WithUnexpectedArgument_ReturnsUsageError()
    {
        var output = new StringWriter();
        var command = new OpenSessionLogCommand(new FakeLogFileLocator(), new FakeFileOpener());
        var runtime = CreateRuntime(output, command);

        var exitCode = await runtime.ExecuteAsync("Open-SessionLog -Name invalid", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Open-SessionLog", output.ToString());
    }

    [Fact]
    public async Task OpenSessionLog_Failure_WhenNoLogExists_ReturnsOne()
    {
        var output = new StringWriter();
        var locator = new FakeLogFileLocator
        {
            LatestLogPath = null,
            LogsDirectoryPath = @"D:\Repos\DataverseTools\logs"
        };
        var command = new OpenSessionLogCommand(locator, new FakeFileOpener());
        var runtime = CreateRuntime(output, command);

        var exitCode = await runtime.ExecuteAsync("Open-SessionLog", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("No session log found", output.ToString());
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

    private sealed class FakeLogFileLocator : OpenSessionLogCommand.ILogFileLocator
    {
        public string? LatestLogPath { get; init; }
        public string LogsDirectoryPath { get; init; } = "logs";

        public string? GetLatestLogFilePath()
        {
            return LatestLogPath;
        }

        public string GetLogsDirectoryPath()
        {
            return LogsDirectoryPath;
        }
    }

    private sealed class FakeFileOpener : OpenSessionLogCommand.IFileOpener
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
