using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands.Core;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Tests;

public class ClearConsoleCommandTests
{
    [Fact]
    public async Task ClearConsole_Success_ClearsConsole()
    {
        var output = new StringWriter();
        var consoleHost = new FakeConsoleHost();
        var command = new ClearConsoleCommand(consoleHost);
        var runtime = CreateRuntime(output, command);

        var exitCode = await runtime.ExecuteAsync("Clear-Console", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.True(consoleHost.WasCleared);
    }

    [Fact]
    public async Task ClearConsole_Alias_Clear_InvokesSameCommand()
    {
        var output = new StringWriter();
        var consoleHost = new FakeConsoleHost();
        var command = new ClearConsoleCommand(consoleHost);
        var runtime = CreateRuntime(output, command);

        var exitCode = await runtime.ExecuteAsync("Clear", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.True(consoleHost.WasCleared);
    }

    [Fact]
    public async Task ClearConsole_WithUnexpectedArgument_ReturnsUsageError()
    {
        var output = new StringWriter();
        var command = new ClearConsoleCommand(new FakeConsoleHost());
        var runtime = CreateRuntime(output, command);

        var exitCode = await runtime.ExecuteAsync("Clear-Console -Name invalid", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Clear-Console", output.ToString());
    }

    [Fact]
    public async Task ClearConsole_Failure_WhenClearThrows_ReturnsOne()
    {
        var output = new StringWriter();
        var command = new ClearConsoleCommand(new ThrowingConsoleHost());
        var runtime = CreateRuntime(output, command);

        var exitCode = await runtime.ExecuteAsync("Clear-Console", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Unable to clear console output", output.ToString());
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

    private sealed class FakeConsoleHost : ClearConsoleCommand.IConsoleHost
    {
        public bool WasCleared { get; private set; }

        public void Clear()
        {
            WasCleared = true;
        }
    }

    private sealed class ThrowingConsoleHost : ClearConsoleCommand.IConsoleHost
    {
        public void Clear()
        {
            throw new InvalidOperationException("clear failed");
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
