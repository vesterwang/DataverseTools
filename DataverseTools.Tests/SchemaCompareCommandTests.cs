using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands.Core;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using DataverseTools.Tests.TestDoubles;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Tests;

public class SchemaCompareCommandTests
{
    [Fact]
    public async Task OpensViewerWithNamedEnvironmentsInOrderWithoutChangingSession()
    {
        var fixture = new Fixture();

        var result = await fixture.Runtime.ExecuteAsync("Open-SchemaCompare -env1 TEST -env2 dev", CancellationToken.None);

        Assert.Equal(0, result);
        Assert.Equal(["test", "dev"], fixture.Connections.Requested);
        Assert.Equal(("test", "dev"), fixture.Viewer.Environments);
        Assert.Null(fixture.Session.ActiveEnvironmentName);
    }

    [Theory]
    [InlineData("-Env1 dev")]
    [InlineData("-Env1 dev -Env2 missing")]
    [InlineData("-Env1 dev -Env2 DEV")]
    public async Task RejectsInvalidEnvironmentArgumentsBeforeConnecting(string arguments)
    {
        var fixture = new Fixture();

        var result = await fixture.Runtime.ExecuteAsync($"Open-SchemaCompare {arguments}", CancellationToken.None);

        Assert.Equal(1, result);
        Assert.Contains("Usage: Open-SchemaCompare", fixture.Output.ToString());
        Assert.Empty(fixture.Connections.Requested);
        Assert.Null(fixture.Viewer.Environments);
    }

    [Fact]
    public async Task ReportsConnectionFailureWithoutOpeningViewer()
    {
        var fixture = new Fixture();
        fixture.Connections.FailingEnvironment = "test";

        var result = await fixture.Runtime.ExecuteAsync("Open-SchemaCompare -Env1 dev -Env2 test", CancellationToken.None);

        Assert.Equal(1, result);
        Assert.Contains("Cannot connect to test.", fixture.Output.ToString());
        Assert.Null(fixture.Viewer.Environments);
    }

    private sealed class Fixture
    {
        public readonly EnvironmentSession Session = new();
        public readonly StringWriter Output = new();
        public readonly RecordingConnectionFactory Connections = new();
        public readonly RecordingViewer Viewer = new();
        public readonly CommandRuntime Runtime;

        public Fixture()
        {
            var configuration = new ToolsConfiguration { Environments = [new() { Name = "dev" }, new() { Name = "test" }] };
            Runtime = new CommandRuntime(Session, configuration, new InMemoryConfigurationStore(configuration),
                Connections, new EarlyBoundInspector(), Output);
            Runtime.RegisterModule(new CommandModule(new OpenSchemaCompareCommand(Viewer)));
        }
    }

    private sealed class CommandModule(IToolCommand command) : IToolModule
    {
        public IEnumerable<IToolCommand> GetCommands() => [command];
    }

    private sealed class RecordingConnectionFactory : IConnectionFactory
    {
        public List<string> Requested { get; } = [];
        public string? FailingEnvironment { get; set; }

        public Task<ServiceClient> ConnectAsync(EnvironmentDefinition environment, CancellationToken cancellationToken)
        {
            Requested.Add(environment.Name);
            return environment.Name == FailingEnvironment
                ? Task.FromException<ServiceClient>(new InvalidOperationException($"Cannot connect to {environment.Name}."))
                : Task.FromResult<ServiceClient>(null!);
        }
    }

    private sealed class RecordingViewer : OpenSchemaCompareCommand.ISchemaCompareUiRunner
    {
        public (string Left, string Right)? Environments { get; private set; }

        public Task<int> RunAsync(TextWriter output, ServiceClient left, ServiceClient right, string leftName,
            string rightName, CancellationToken cancellationToken)
        {
            Environments = (leftName, rightName);
            return Task.FromResult(0);
        }
    }
}
