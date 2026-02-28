using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands.Core;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Tests;

public class AuditHistoryViewerCommandTests
{
    [Fact]
    public async Task OpenAuditHistoryViewer_Success_OpensUi()
    {
        var output = new StringWriter();
        var uiRunner = new FakeAuditHistoryViewerUiRunner();
        var command = new OpenAuditHistoryViewerCommand(uiRunner);
        var runtime = CreateRuntimeWithActiveEnvironment(output, command);

        var exitCode = await runtime.ExecuteAsync("Open-AuditHistoryViewer", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.True(uiRunner.WasInvoked);
        Assert.Equal("dev", uiRunner.LastEnvironmentName);
        Assert.Equal("https://org.crm.dynamics.com", uiRunner.LastEnvironmentUrl);
    }

    [Fact]
    public async Task OpenAuditHistoryViewer_WithUnexpectedArgument_ReturnsUsageError()
    {
        var output = new StringWriter();
        var command = new OpenAuditHistoryViewerCommand(new FakeAuditHistoryViewerUiRunner());
        var runtime = CreateRuntimeWithActiveEnvironment(output, command);

        var exitCode = await runtime.ExecuteAsync("Open-AuditHistoryViewer -Name invalid", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Open-AuditHistoryViewer", output.ToString());
    }

    [Fact]
    public async Task OpenAuditHistoryViewer_Failure_WhenUiThrows_ReturnsOne()
    {
        var output = new StringWriter();
        var uiRunner = new FakeAuditHistoryViewerUiRunner
        {
            Handler = (_, _, _, _, _) => throw new InvalidOperationException("ui failed")
        };
        var command = new OpenAuditHistoryViewerCommand(uiRunner);
        var runtime = CreateRuntimeWithActiveEnvironment(output, command);

        var exitCode = await runtime.ExecuteAsync("Open-AuditHistoryViewer", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Command failed: ui failed", output.ToString());
    }

    private static CommandRuntime CreateRuntimeWithActiveEnvironment(TextWriter output, IToolCommand command)
    {
        var configuration = new ToolsConfiguration
        {
            Environments =
            [
                new EnvironmentDefinition
                {
                    Name = "dev",
                    ConnectionString = "AuthType=OAuth;Url=https://org.crm.dynamics.com;ClientId=app;RedirectUri=http://localhost;"
                }
            ]
        };

        var session = new EnvironmentSession();
        session.UseEnvironment("dev");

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

    private sealed class FakeAuditHistoryViewerUiRunner : OpenAuditHistoryViewerCommand.IAuditHistoryViewerUiRunner
    {
        public Func<TextWriter, ServiceClient, string, string?, CancellationToken, Task<int>>? Handler { get; init; }
        public bool WasInvoked { get; private set; }
        public string? LastEnvironmentName { get; private set; }
        public string? LastEnvironmentUrl { get; private set; }

        public Task<int> RunAsync(TextWriter output, ServiceClient connection, string environmentName, string? environmentUrl, CancellationToken cancellationToken)
        {
            WasInvoked = true;
            LastEnvironmentName = environmentName;
            LastEnvironmentUrl = environmentUrl;
            if (Handler is null)
            {
                return Task.FromResult(0);
            }

            return Handler(output, connection, environmentName, environmentUrl, cancellationToken);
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
