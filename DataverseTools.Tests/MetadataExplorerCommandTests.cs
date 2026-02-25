using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands.Core;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Metadata;
using System.Reflection;

namespace DataverseTools.Tests;

public class MetadataExplorerCommandTests
{
    [Fact]
    public async Task OpenMetadataExplorer_Success_OpensWindowsUi()
    {
        var output = new StringWriter();
        var uiRunner = new FakeMetadataExplorerUiRunner();
        var command = new OpenMetadataExplorerCommand(uiRunner);
        var runtime = CreateRuntimeWithActiveEnvironment(output, command);

        var exitCode = await runtime.ExecuteAsync("Open-MetadataExplorer", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.True(uiRunner.WasInvoked);
        Assert.Equal("dev", uiRunner.LastEnvironmentName);
        Assert.Equal("https://org.crm.dynamics.com", uiRunner.LastEnvironmentUrl);
    }

    [Fact]
    public async Task OpenMetadataExplorer_WithUnexpectedArgument_ReturnsUsageError()
    {
        var output = new StringWriter();
        var command = new OpenMetadataExplorerCommand(new FakeMetadataExplorerUiRunner());
        var runtime = CreateRuntimeWithActiveEnvironment(output, command);

        var exitCode = await runtime.ExecuteAsync("Open-MetadataExplorer -Name invalid", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Open-MetadataExplorer", output.ToString());
    }

    [Fact]
    public async Task OpenMetadataExplorer_Failure_WhenUiThrows_ReturnsOne()
    {
        var output = new StringWriter();
        var uiRunner = new FakeMetadataExplorerUiRunner
        {
            Handler = (_, _, _, _, _) => throw new InvalidOperationException("ui failed")
        };
        var command = new OpenMetadataExplorerCommand(uiRunner);
        var runtime = CreateRuntimeWithActiveEnvironment(output, command);

        var exitCode = await runtime.ExecuteAsync("Open-MetadataExplorer", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Command failed: ui failed", output.ToString());
    }

    [Fact]
    public void OpenMetadataExplorer_BuildPowerAppsTableUrl_UsesEntityMetadataPath()
    {
        var runnerType = typeof(OpenMetadataExplorerCommand)
            .GetNestedType("BrowserMetadataExplorerUiRunner", BindingFlags.NonPublic);
        Assert.NotNull(runnerType);

        var metadataCacheType = runnerType!
            .GetNestedType("MetadataCache", BindingFlags.NonPublic);
        Assert.NotNull(metadataCacheType);

        var method = metadataCacheType!
            .GetMethod("BuildPowerAppsTableUrl", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);

        var entityMetadataId = Guid.Parse("70816501-edb9-4740-a16c-6a5efbc05d84");
        var environmentId = "cb5f5353-4c57-e82a-a84f-eb5a9d0a4c00";
        var url = (string?)method!.Invoke(null, [environmentId, entityMetadataId]);

        Assert.Equal(
            "https://make.powerapps.com/environments/cb5f5353-4c57-e82a-a84f-eb5a9d0a4c00/entities/70816501-edb9-4740-a16c-6a5efbc05d84",
            url);

        var missingMetadataUrl = (string?)method.Invoke(null, [environmentId, null]);
        Assert.Null(missingMetadataUrl);
    }

    [Fact]
    public void OpenMetadataExplorer_BuildChoiceSummary_IncludesChoiceValuesAndLabels()
    {
        var runnerType = typeof(OpenMetadataExplorerCommand)
            .GetNestedType("BrowserMetadataExplorerUiRunner", BindingFlags.NonPublic);
        Assert.NotNull(runnerType);

        var metadataCacheType = runnerType!
            .GetNestedType("MetadataCache", BindingFlags.NonPublic);
        Assert.NotNull(metadataCacheType);

        var method = metadataCacheType!
            .GetMethod("BuildChoiceSummary", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);

        var attribute = new PicklistAttributeMetadata
        {
            LogicalName = "statuscode",
            OptionSet = new OptionSetMetadata
            {
                Options =
                {
                    new OptionMetadata(new Label("Active", 1033), 1),
                    new OptionMetadata(new Label("Inactive", 1033), 2)
                }
            }
        };

        var summary = (string?)method!.Invoke(null, [attribute]);
        Assert.Contains("1: Active", summary);
        Assert.Contains("2: Inactive", summary);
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

    private sealed class FakeMetadataExplorerUiRunner : OpenMetadataExplorerCommand.IMetadataExplorerUiRunner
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
