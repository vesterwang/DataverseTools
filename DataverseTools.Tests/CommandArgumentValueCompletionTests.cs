using DataverseTools.Core.Commands.Core;
using DataverseTools.Core.Commands.EarlyBound;
using DataverseTools.Core.Commands.Environment;
using DataverseTools.Core.Commands.Schedule;
using DataverseTools.Core.Commands.Solution;
using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using DataverseTools.Tests.TestDoubles;

namespace DataverseTools.Tests;

public class CommandArgumentValueCompletionTests
{
    [Fact]
    public void GetArgumentValueMatches_UseEnvironmentName_ReturnsConfiguredEnvironmentNames()
    {
        var runtime = CreateRuntime(new ToolsConfiguration
        {
            Environments =
            [
                new EnvironmentDefinition { Name = "dev", ConnectionString = "AuthType=OAuth;Url=https://dev.crm.dynamics.com;ClientId=app;RedirectUri=http://localhost;" },
                new EnvironmentDefinition { Name = "test", ConnectionString = "AuthType=OAuth;Url=https://test.crm.dynamics.com;ClientId=app;RedirectUri=http://localhost;" }
            ]
        });

        var matches = runtime.GetArgumentValueMatches(
            new UseEnvironmentCommand(),
            "Name",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            "de");

        Assert.Equal(new[] { "dev" }, matches);
    }

    [Fact]
    public void GetArgumentValueMatches_EnableCommandName_ReturnsDisabledCommands()
    {
        var runtime = CreateRuntime(new ToolsConfiguration
        {
            DisabledCommands = ["Open-MetadataExplorer", "Open-SecurityRoleMatrix"]
        });

        var matches = runtime.GetArgumentValueMatches(
            new EnableCommandCommand(),
            "Name",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            "open");

        Assert.Equal(new[] { "Open-MetadataExplorer", "Open-SecurityRoleMatrix" }, matches);
    }

    [Fact]
    public void GetArgumentValueMatches_DisableCommandName_ReturnsRegisteredCommands()
    {
        var runtime = CreateRuntime(new ToolsConfiguration());
        runtime.RegisterModule(new TestCommandModule("Open-MetadataExplorer", (_, _, _) => Task.FromResult(0), requiresActiveEnvironment: false));
        runtime.RegisterModule(new TestCommandModule("Open-SecurityRoleMatrix", (_, _, _) => Task.FromResult(0), requiresActiveEnvironment: false));

        var matches = runtime.GetArgumentValueMatches(
            new DisableCommandCommand(),
            "Name",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            "open");

        Assert.Equal(new[] { "Open-MetadataExplorer", "Open-SecurityRoleMatrix" }, matches);
    }

    [Fact]
    public void GetArgumentValueMatches_GetTaskId_ReturnsSavedTaskIds()
    {
        var runtime = CreateRuntime(new ToolsConfiguration
        {
            ScheduledTasks =
            [
                new ScheduledTaskDefinition { Id = "task-one", CommandLine = "List-Command" },
                new ScheduledTaskDefinition { Id = "task-two", CommandLine = "List-Command" }
            ]
        });

        var matches = runtime.GetArgumentValueMatches(
            new GetTaskCommand(),
            "Id",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            "task-");

        Assert.Equal(new[] { "task-one", "task-two" }, matches);
    }

    [Fact]
    public void GetArgumentValueMatches_GetTaskStatus_ReturnsKnownStatuses()
    {
        var runtime = CreateRuntime(new ToolsConfiguration());

        var matches = runtime.GetArgumentValueMatches(
            new GetTaskCommand(),
            "Status",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            "pen");

        Assert.Equal(new[] { "Pending" }, matches);
    }

    [Fact]
    public void GetArgumentValueMatches_CompareMetadataObject_UsesAllowedValues()
    {
        var runtime = CreateRuntime(new ToolsConfiguration());

        var matches = runtime.GetArgumentValueMatches(
            new CompareMetadataCommand(),
            "Object",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            "env");

        Assert.Equal(new[] { "environmentvariable" }, matches);
    }

    [Fact]
    public void GetArgumentValueMatches_CompareMetadataSourceAlias_ReturnsEnvironmentNames()
    {
        var runtime = CreateRuntime(new ToolsConfiguration
        {
            Environments =
            [
                new EnvironmentDefinition { Name = "dev", ConnectionString = "AuthType=OAuth;Url=https://dev.crm.dynamics.com;ClientId=app;RedirectUri=http://localhost;" },
                new EnvironmentDefinition { Name = "prod", ConnectionString = "AuthType=OAuth;Url=https://prod.crm.dynamics.com;ClientId=app;RedirectUri=http://localhost;" }
            ]
        });

        var matches = runtime.GetArgumentValueMatches(
            new CompareMetadataCommand(),
            "SourceEnvironment",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            "pr");

        Assert.Equal(new[] { "prod" }, matches);
    }

    [Fact]
    public void GetArgumentValueMatches_CommandProvidedSuggestions_AreIncluded()
    {
        var runtime = CreateRuntime(new ToolsConfiguration());
        var command = new TestValueCompletionCommand();
        var assigned = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Category"] = "Prod"
        };

        var matches = runtime.GetArgumentValueMatches(
            command,
            "Name",
            assigned,
            "prod-");

        Assert.Equal(new[] { "prod-api", "prod-worker" }, matches);
    }

    [Fact]
    public void GetArgumentValueMatches_ListCommandCategory_ReturnsAvailableCategories()
    {
        var runtime = CreateRuntime(new ToolsConfiguration());
        runtime.RegisterModule(new TestCommandModule("Open-MetadataExplorer", (_, _, _) => Task.FromResult(0), requiresActiveEnvironment: false));

        var matches = runtime.GetArgumentValueMatches(
            new ListCommandCommand(),
            "Category",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            "Plugins.");

        Assert.Equal(new[] { "Plugins.TestDoubles" }, matches);
    }

    [Fact]
    public void GetArgumentValueMatches_DeploySolutionSource_ReturnsConfiguredEnvironmentNames()
    {
        var runtime = CreateRuntime(new ToolsConfiguration
        {
            Environments =
            [
                new EnvironmentDefinition { Name = "dev", ConnectionString = "AuthType=OAuth;Url=https://dev.crm.dynamics.com;ClientId=app;RedirectUri=http://localhost;" },
                new EnvironmentDefinition { Name = "prod", ConnectionString = "AuthType=OAuth;Url=https://prod.crm.dynamics.com;ClientId=app;RedirectUri=http://localhost;" }
            ]
        });

        var matches = runtime.GetArgumentValueMatches(
            new DeploySolutionCommand(),
            "Source",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            "pr");

        Assert.Equal(new[] { "prod" }, matches);
    }

    [Fact]
    public void GetArgumentValueMatches_GetHelpName_ReturnsAllCommandNames()
    {
        var runtime = CreateRuntime(new ToolsConfiguration());
        runtime.RegisterModule(new TestCommandModule("Open-MetadataExplorer", (_, _, _) => Task.FromResult(0), requiresActiveEnvironment: false));

        var matches = runtime.GetArgumentValueMatches(
            new GetHelpCommand(),
            "Name",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            "Open-");

        Assert.Equal(new[] { "Open-MetadataExplorer" }, matches);
    }

    [Fact]
    public void GetArgumentValueMatches_AddTaskName_ReturnsExistingTaskNames()
    {
        var runtime = CreateRuntime(new ToolsConfiguration
        {
            ScheduledTasks =
            [
                new ScheduledTaskDefinition { Id = "task-a", Name = "nightly", CommandLine = "List-Command" },
                new ScheduledTaskDefinition { Id = "task-b", Name = "release", CommandLine = "List-Command" }
            ]
        });

        var matches = runtime.GetArgumentValueMatches(
            new AddTaskCommand(),
            "Name",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            "ni");

        Assert.Equal(new[] { "nightly" }, matches);
    }

    [Fact]
    public void GetArgumentValueMatches_GenerateEarlyBoundToolPath_ReturnsConfiguredPath()
    {
        var runtime = CreateRuntime(new ToolsConfiguration
        {
            EarlyBoundToolPath = @"C:\tools\CrmSvcUtil.exe"
        });

        var matches = runtime.GetArgumentValueMatches(
            new GenerateEarlyBoundClassesCommand(),
            "ToolPath",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            "C:\\tools");

        Assert.Equal(new[] { @"C:\tools\CrmSvcUtil.exe" }, matches);
    }

    private static CommandRuntime CreateRuntime(ToolsConfiguration configuration)
    {
        return new CommandRuntime(
            new EnvironmentSession(),
            configuration,
            new InMemoryConfigurationStore(configuration),
            new ThrowingConnectionFactory(),
            new EarlyBoundInspector(),
            TextWriter.Null);
    }

    private sealed class TestValueCompletionCommand : IToolCommand, IArgumentValueCompletionProvider
    {
        public string Name => "Test-ValueCompletion";
        public string Description => "Test command.";
        public string Usage => "Usage: Test-ValueCompletion -Name <value>";

        [CommandArgument("Name", Required = true)]
        [CommandArgument("Category")]
        public Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            return Task.FromResult(0);
        }

        public IEnumerable<string> GetArgumentValueSuggestions(
            CommandContext context,
            string argumentName,
            IReadOnlyDictionary<string, string> assignedArguments,
            string? prefix)
        {
            _ = context;
            _ = prefix;

            if (!argumentName.Equals("Name", StringComparison.OrdinalIgnoreCase))
            {
                return [];
            }

            if (!assignedArguments.TryGetValue("Category", out var category)
                || !category.Equals("Prod", StringComparison.OrdinalIgnoreCase))
            {
                return [];
            }

            return ["prod-api", "prod-worker"];
        }
    }
}
