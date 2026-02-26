using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands.Core;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Tests;

public class FastSearchCommandTests
{
    [Fact]
    public async Task OpenFastSearch_Success_OpensWindowsUi()
    {
        var output = new StringWriter();
        var uiRunner = new FakeFastSearchUiRunner();
        var command = new OpenFastSearchCommand(new FakeFastSearchOperations(), uiRunner);
        var runtime = CreateRuntimeWithActiveEnvironment(output, command);

        var exitCode = await runtime.ExecuteAsync("Open-FastSearch", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.True(uiRunner.WasInvoked);
        Assert.Equal("dev", uiRunner.LastEnvironmentName);
        Assert.Equal("https://org.crm.dynamics.com", uiRunner.LastEnvironmentUrl);
    }

    [Fact]
    public async Task OpenFastSearch_NoArguments_ReturnsSuccess()
    {
        var output = new StringWriter();
        var command = new OpenFastSearchCommand(new FakeFastSearchOperations(), new FakeFastSearchUiRunner());
        var runtime = CreateRuntimeWithActiveEnvironment(output, command);

        var exitCode = await runtime.ExecuteAsync("Open-FastSearch", CancellationToken.None);

        Assert.Equal(0, exitCode);
    }

    [Fact]
    public async Task OpenFastSearch_Failure_WhenOperationsThrow_ReturnsOne()
    {
        var output = new StringWriter();
        var uiRunner = new FakeFastSearchUiRunner
        {
            Handler = (_, _, _, _, _, _, _) => throw new InvalidOperationException("ui failed")
        };
        var command = new OpenFastSearchCommand(new FakeFastSearchOperations(), uiRunner);
        var runtime = CreateRuntimeWithActiveEnvironment(output, command);

        var exitCode = await runtime.ExecuteAsync("Open-FastSearch", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Command failed: ui failed", output.ToString());
    }

    [Fact]
    public async Task OpenFastSearch_Cancelled_DisposedHandleRace_ReturnsSuccess()
    {
        var output = new StringWriter();
        var cancellationTokenSource = new CancellationTokenSource();
        cancellationTokenSource.Cancel();

        var uiRunner = new FakeFastSearchUiRunner
        {
            Handler = (_, _, _, _, _, _, _) => throw new ObjectDisposedException("System.Threading.ThreadPoolBoundHandle")
        };

        var command = new OpenFastSearchCommand(new FakeFastSearchOperations(), uiRunner);
        var runtime = CreateRuntimeWithActiveEnvironment(output, command);

        var exitCode = await runtime.ExecuteAsync("Open-FastSearch", cancellationTokenSource.Token);

        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("Command failed", output.ToString());
    }

    [Fact]
    public async Task OpenFastSearch_UiClose_ResponseSubmittedRace_ReturnsSuccess()
    {
        var output = new StringWriter();
        var uiRunner = new FakeFastSearchUiRunner
        {
            Handler = (_, _, _, _, _, _, _) => throw new InvalidOperationException("This operation cannot be performed after the response has been submitted.")
        };

        var command = new OpenFastSearchCommand(new FakeFastSearchOperations(), uiRunner);
        var runtime = CreateRuntimeWithActiveEnvironment(output, command);

        var exitCode = await runtime.ExecuteAsync("Open-FastSearch", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("Command failed", output.ToString());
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

    private sealed class FakeFastSearchOperations : IFastSearchOperations
    {
        public Func<ServiceClient, FastSearchQuery, int, int, string?, CancellationToken, Task<FastSearchPageResult>>? Handler { get; init; }

        public Task<FastSearchPageResult> QueryPageAsync(
            ServiceClient connection,
            FastSearchQuery query,
            int pageNumber,
            int pageSize,
            string? pagingCookie,
            CancellationToken cancellationToken)
        {
            if (Handler is null)
            {
                return Task.FromResult(new FastSearchPageResult(pageNumber, [], false, null, null, null));
            }

            return Handler(connection, query, pageNumber, pageSize, pagingCookie, cancellationToken);
        }
    }

    private sealed class FakeFastSearchUiRunner : OpenFastSearchCommand.IFastSearchUiRunner
    {
        public Func<TextWriter, ServiceClient, IFastSearchOperations, string, string?, int, CancellationToken, Task<int>>? Handler { get; init; }
        public bool WasInvoked { get; private set; }
        public string? LastEnvironmentName { get; private set; }
        public string? LastEnvironmentUrl { get; private set; }

        public Task<int> RunAsync(
            TextWriter output,
            ServiceClient connection,
            IFastSearchOperations operations,
            string environmentName,
            string? environmentUrl,
            int defaultPageSize,
            CancellationToken cancellationToken)
        {
            WasInvoked = true;
            LastEnvironmentName = environmentName;
            LastEnvironmentUrl = environmentUrl;
            if (Handler is null)
            {
                return Task.FromResult(0);
            }

            return Handler(output, connection, operations, environmentName, environmentUrl, defaultPageSize, cancellationToken);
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
