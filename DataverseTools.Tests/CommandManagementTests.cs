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
                "Get-EarlyBoundInfo"
            ]
        };
        var runtime = CreateRuntime(configuration, output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("List-Command -IncludeDisabled true", CancellationToken.None);

        Assert.Equal(0, exitCode);
        var text = output.ToString();
        Assert.Contains("Commands:", text);
        Assert.Contains("[Environment]", text);
        Assert.Contains("[EarlyBound]", text);
        Assert.Contains("- List-Command - Lists commands with optional category/name filters.", text);
        Assert.Contains("[EarlyBound]", text);
        Assert.Contains($"{ApplyStrikeThrough("Get-EarlyBoundInfo")} - Shows early-bound context types for active environment.", text);
    }

    [Fact]
    public async Task ListCommand_WithCategoryFilter_ReturnsCategoryCommandsOnly()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("List-Command -Category EarlyBound", CancellationToken.None);

        Assert.Equal(0, exitCode);
        var text = output.ToString();
        Assert.Contains("[EarlyBound]", text);
        Assert.Contains("Generate-EarlyBoundClasses", text);
        Assert.DoesNotContain("[Environment]", text);
    }

    [Fact]
    public async Task ListCommand_EnvironmentCategory_IncludesCompareMetadata()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("List-Command -Category Environment", CancellationToken.None);

        Assert.Equal(0, exitCode);
        var text = output.ToString();
        Assert.Contains("[Environment]", text);
        Assert.Contains("Compare-Metadata", text);
    }

    [Fact]
    public async Task ListCommand_WithNameFilterAndIncludeDisabled_FiltersBothSets()
    {
        var output = new StringWriter();
        var configuration = new ToolsConfiguration
        {
            DisabledCommands =
            [
                "Get-EarlyBoundInfo",
                "Invoke-Test"
            ]
        };

        var runtime = CreateRuntime(configuration, output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("List-Command -Name Early -IncludeDisabled true", CancellationToken.None);

        Assert.Equal(0, exitCode);
        var text = output.ToString();
        Assert.Contains($"{ApplyStrikeThrough("Get-EarlyBoundInfo")} - Shows early-bound context types for active environment.", text);
        Assert.DoesNotContain("Invoke-Test", text);
    }

    [Fact]
    public async Task ListCommand_WithMissingCategoryValue_PrintsUsageAndReturnsOne()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("List-Command -Category", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: List-Command", output.ToString());
    }

    [Fact]
    public async Task ListCommand_WithInvalidIncludeDisabledValue_PrintsValidationErrorAndReturnsOne()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("List-Command -IncludeDisabled maybe", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Argument '-IncludeDisabled' must be Boolean", output.ToString());
    }

    [Fact]
    public async Task DisableCommand_RequiresNameArgument()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Disable-Command", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Disable-Command -Name <Verb-Noun>", output.ToString());
    }

    [Fact]
    public async Task DisableCommand_ProtectedCommand_ReturnsError()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Disable-Command -Name List-Command", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("is protected and cannot be disabled", output.ToString());
    }

    [Fact]
    public async Task DisableCommand_DisablesCommandAndPersists()
    {
        var output = new StringWriter();
        var configuration = new ToolsConfiguration();
        var runtime = CreateRuntime(configuration, output, out var store);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Disable-Command -Name Get-EarlyBoundInfo", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Contains("Get-EarlyBoundInfo", configuration.DisabledCommands);
        Assert.Equal(1, store.SaveCount);
        Assert.DoesNotContain(runtime.RegisteredCommands, command => command.Name.Equals("Get-EarlyBoundInfo", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("Target environment:", output.ToString());
    }

    [Fact]
    public async Task EnableCommand_RequiresNameArgument()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Enable-Command", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Enable-Command -Name <Verb-Noun>", output.ToString());
    }

    [Fact]
    public async Task EnableCommand_WhenCommandIsNotDisabled_ReturnsError()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Enable-Command -Name Get-EarlyBoundInfo", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("is not disabled", output.ToString());
    }

    [Fact]
    public async Task EnableCommand_EnablesCommandAndPersists()
    {
        var output = new StringWriter();
        var configuration = new ToolsConfiguration
        {
            DisabledCommands =
            [
                "Get-EarlyBoundInfo"
            ]
        };
        var runtime = CreateRuntime(configuration, output, out var store);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Enable-Command -Name Get-EarlyBoundInfo", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.DoesNotContain(configuration.DisabledCommands, commandName => commandName.Equals("Get-EarlyBoundInfo", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1, store.SaveCount);
        Assert.Contains(runtime.RegisteredCommands, command => command.Name.Equals("Get-EarlyBoundInfo", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("Target environment:", output.ToString());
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
                    Name = "dev"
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

    private static string ApplyStrikeThrough(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return $"\u001b[9m{value}\u001b[0m";
    }
}
