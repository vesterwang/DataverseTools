using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Tests;

public class CommandManagementTests
{
    [Fact]
    public async Task ListCommand_ShowsActiveAndDisabledCommands()
    {
        var output = new StringWriter();
        var configuration = new ToolsConfiguration
        {
            DisabledCommands =
            [
                "Get-WhoAmI"
            ]
        };
        var runtime = CreateRuntime(configuration, output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("List-Command", CancellationToken.None);

        Assert.Equal(0, exitCode);
        var text = output.ToString();
        Assert.Contains("Active commands:", text);
        Assert.Contains("[Environment]", text);
        Assert.Contains("[EarlyBound]", text);
        Assert.Contains("Disabled commands:", text);
        Assert.Contains("Get-WhoAmI", text);
    }

    [Fact]
    public async Task QueryCommand_RequiresNameArgument()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Query-Command", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Query-Command -Name <text>", output.ToString());
    }

    [Fact]
    public async Task GetCommand_WithCategory_ReturnsCategoryCommandsOnly()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Get-Command -Category EarlyBound", CancellationToken.None);

        Assert.Equal(0, exitCode);
        var text = output.ToString();
        Assert.Contains("[EarlyBound]", text);
        Assert.Contains("Generate-EarlyBoundClasses", text);
        Assert.DoesNotContain("[Environment]", text);
    }

    [Fact]
    public async Task GetCommand_WithUnknownCategory_WritesNoMatchMessage()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Get-Command -Category MissingCategory", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Contains("No commands found for category 'MissingCategory'", output.ToString());
    }

    [Fact]
    public async Task DeleteCommand_RequiresNameArgument()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Delete-Command", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Delete-Command -Name <Verb-Noun>", output.ToString());
    }

    [Fact]
    public async Task DeleteCommand_ProtectedCommand_ReturnsError()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Delete-Command -Name Get-Command", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("is protected and cannot be deleted", output.ToString());
    }

    [Fact]
    public async Task QueryCommand_IncludesCategoryInResult()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Query-Command -Name EarlyBound", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Contains("[EarlyBound]", output.ToString());
    }

    [Fact]
    public async Task DeleteCommand_DisablesCommandAndPersists()
    {
        var output = new StringWriter();
        var configuration = new ToolsConfiguration();
        var runtime = CreateRuntime(configuration, output, out var store);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Delete-Command -Name Get-EarlyBoundInfo", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Contains("Get-EarlyBoundInfo", configuration.DisabledCommands);
        Assert.Equal(1, store.SaveCount);
        Assert.DoesNotContain(runtime.RegisteredCommands, command => command.Name.Equals("Get-EarlyBoundInfo", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task UseEnvironment_SetsSessionAndPersistsDefaultEnvironment()
    {
        var output = new StringWriter();
        var configuration = new ToolsConfiguration
        {
            Environments =
            [
                new EnvironmentDefinition
                {
                    Name = "dev",
                    Url = "https://org.crm.dynamics.com"
                }
            ]
        };

        var runtime = CreateRuntime(configuration, output, out var store);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Use-Environment -Name dev", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Equal("dev", configuration.ActiveEnvironmentName);
        Assert.Equal(1, store.SaveCount);
        Assert.Contains("Active environment: dev", output.ToString());
    }

    private static CommandRuntime CreateRuntime(ToolsConfiguration configuration, TextWriter output, out InMemoryConfigurationStore store)
    {
        store = new InMemoryConfigurationStore(configuration);

        return new CommandRuntime(
            new EnvironmentSession(),
            configuration,
            store,
            new ThrowingConnectionFactory(),
            new EarlyBoundInspector(),
            output);
    }

    private sealed class InMemoryConfigurationStore(ToolsConfiguration configuration) : IConfigurationStore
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

    private sealed class ThrowingConnectionFactory : IConnectionFactory
    {
        public Task<ServiceClient> ConnectAsync(EnvironmentDefinition environment, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("Connection should not be used in command-management tests.");
        }
    }
}
