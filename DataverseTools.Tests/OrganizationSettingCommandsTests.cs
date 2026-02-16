using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands.Environment;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Tests;

public class OrganizationSettingCommandsTests
{
    [Fact]
    public async Task ListOrganizationSetting_Success_PrintsSettings()
    {
        var output = new StringWriter();
        var operations = new FakeOrganizationSettingsOperations
        {
            ListHandler = (_, _) => Task.FromResult<IReadOnlyCollection<OrganizationSettingEntry>>(
            [
                new OrganizationSettingEntry("CreateSPFoldersUsingNameandGuid", "false"),
                new OrganizationSettingEntry("AllowLegacyClientExperience", "true")
            ])
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new ListOrganizationSettingCommand(operations));

        var exitCode = await runtime.ExecuteAsync("List-OrganizationSetting", CancellationToken.None);

        Assert.Equal(0, exitCode);
        var text = output.ToString();
        Assert.Contains("CreateSPFoldersUsingNameandGuid = false", text);
        Assert.Contains("AllowLegacyClientExperience = true", text);
    }

    [Fact]
    public async Task ListOrganizationSetting_Failure_WhenOperationsThrow_ReturnsOne()
    {
        var output = new StringWriter();
        var operations = new FakeOrganizationSettingsOperations
        {
            ListHandler = (_, _) => throw new InvalidOperationException("list failed")
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new ListOrganizationSettingCommand(operations));

        var exitCode = await runtime.ExecuteAsync("List-OrganizationSetting", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Command failed: list failed", output.ToString());
    }

    [Fact]
    public async Task GetOrganizationSetting_Success_PrintsSetting()
    {
        var output = new StringWriter();
        var operations = new FakeOrganizationSettingsOperations
        {
            GetHandler = (_, name, _) => Task.FromResult<OrganizationSettingEntry?>(
                new OrganizationSettingEntry(name, "false"))
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new GetOrganizationSettingCommand(operations));

        var exitCode = await runtime.ExecuteAsync("Get-OrganizationSetting -Name CreateSPFoldersUsingNameandGuid", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Contains("CreateSPFoldersUsingNameandGuid = false", output.ToString());
    }

    [Fact]
    public async Task GetOrganizationSetting_MissingRequiredArgument_ReturnsUsageError()
    {
        var output = new StringWriter();
        var runtime = CreateRuntimeWithActiveEnvironment(output, new GetOrganizationSettingCommand(new FakeOrganizationSettingsOperations()));

        var exitCode = await runtime.ExecuteAsync("Get-OrganizationSetting", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Get-OrganizationSetting -Name <settingName>", output.ToString());
    }

    [Fact]
    public async Task GetOrganizationSetting_NotFound_ReturnsOne()
    {
        var output = new StringWriter();
        var operations = new FakeOrganizationSettingsOperations
        {
            GetHandler = (_, _, _) => Task.FromResult<OrganizationSettingEntry?>(null)
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new GetOrganizationSettingCommand(operations));

        var exitCode = await runtime.ExecuteAsync("Get-OrganizationSetting -Name MissingSetting", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Setting 'MissingSetting' not found.", output.ToString());
    }

    [Fact]
    public async Task UpdateOrganizationSetting_Success_UpdatesSetting()
    {
        var output = new StringWriter();
        string? updatedName = null;
        string? updatedValue = null;
        var operations = new FakeOrganizationSettingsOperations
        {
            UpsertHandler = (_, name, value, _) =>
            {
                updatedName = name;
                updatedValue = value;
                return Task.FromResult(new OrganizationSettingEntry(name, value));
            }
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new UpdateOrganizationSettingCommand(operations));

        var exitCode = await runtime.ExecuteAsync("Update-OrganizationSetting -Name CreateSPFoldersUsingNameandGuid -Value false", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Equal("CreateSPFoldersUsingNameandGuid", updatedName);
        Assert.Equal("false", updatedValue);
        Assert.Contains("Updated setting: CreateSPFoldersUsingNameandGuid = false", output.ToString());
    }

    [Fact]
    public async Task UpdateOrganizationSetting_MissingRequiredArgument_ReturnsUsageError()
    {
        var output = new StringWriter();
        var runtime = CreateRuntimeWithActiveEnvironment(output, new UpdateOrganizationSettingCommand(new FakeOrganizationSettingsOperations()));

        var exitCode = await runtime.ExecuteAsync("Update-OrganizationSetting -Name CreateSPFoldersUsingNameandGuid", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Update-OrganizationSetting -Name <settingName> -Value <settingValue>", output.ToString());
    }

    [Fact]
    public async Task UpdateOrganizationSetting_Failure_WhenOperationsThrow_ReturnsOne()
    {
        var output = new StringWriter();
        var operations = new FakeOrganizationSettingsOperations
        {
            UpsertHandler = (_, _, _, _) => throw new InvalidOperationException("update failed")
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new UpdateOrganizationSettingCommand(operations));

        var exitCode = await runtime.ExecuteAsync("Update-OrganizationSetting -Name CreateSPFoldersUsingNameandGuid -Value false", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Command failed: update failed", output.ToString());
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
                    Url = "https://dev.crm.dynamics.com"
                }
            ]
        };

        var session = new EnvironmentSession();
        session.UseEnvironment("dev");

        return CreateRuntime(configuration, session, output, command);
    }

    private static CommandRuntime CreateRuntime(
        ToolsConfiguration configuration,
        EnvironmentSession session,
        TextWriter output,
        IToolCommand command)
    {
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

    private sealed class FakeOrganizationSettingsOperations : IOrganizationSettingsOperations
    {
        public Func<ServiceClient, CancellationToken, Task<IReadOnlyCollection<OrganizationSettingEntry>>>? ListHandler { get; init; }
        public Func<ServiceClient, string, CancellationToken, Task<OrganizationSettingEntry?>>? GetHandler { get; init; }
        public Func<ServiceClient, string, string, CancellationToken, Task<OrganizationSettingEntry>>? UpsertHandler { get; init; }

        public Task<IReadOnlyCollection<OrganizationSettingEntry>> ListSettingsAsync(ServiceClient connection, CancellationToken cancellationToken)
        {
            if (ListHandler is null)
            {
                return Task.FromResult<IReadOnlyCollection<OrganizationSettingEntry>>([]);
            }

            return ListHandler(connection, cancellationToken);
        }

        public Task<OrganizationSettingEntry?> GetSettingAsync(ServiceClient connection, string settingName, CancellationToken cancellationToken)
        {
            if (GetHandler is null)
            {
                return Task.FromResult<OrganizationSettingEntry?>(null);
            }

            return GetHandler(connection, settingName, cancellationToken);
        }

        public Task<OrganizationSettingEntry> UpsertSettingAsync(ServiceClient connection, string settingName, string settingValue, CancellationToken cancellationToken)
        {
            if (UpsertHandler is null)
            {
                return Task.FromResult(new OrganizationSettingEntry(settingName, settingValue));
            }

            return UpsertHandler(connection, settingName, settingValue, cancellationToken);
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
