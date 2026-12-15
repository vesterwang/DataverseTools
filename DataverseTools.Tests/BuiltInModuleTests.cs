using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using DataverseTools.Tests.TestDoubles;

namespace DataverseTools.Tests;


public class BuiltInModuleTests
{
    [Fact]
    public async Task ListCommand_ListsBuiltInCommands()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), new EnvironmentSession(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("List-Command", CancellationToken.None);

        Assert.Equal(0, exitCode);
        var text = output.ToString();
        Assert.Contains("Generate-EarlyBoundClasses", text);
        Assert.Contains("Renew-EarlyBoundClasses", text);
        Assert.Contains("List-Solution", text);
        Assert.Contains("Deploy-Solution", text);
        Assert.Contains("List-OrganizationSetting", text);
        Assert.Contains("Get-OrganizationSetting", text);
        Assert.Contains("Update-OrganizationSetting", text);
        Assert.Contains("List-Environment", text);
        Assert.Contains("Invoke-Batch", text);
        Assert.Contains("Open-FastSearch", text);
        Assert.Contains("Open-ConfigFile", text);
        Assert.Contains("Open-MetadataExplorer", text);
        Assert.Contains("Open-SchemaCompare", text);
        Assert.Contains("Open-SessionLog", text);
        Assert.Contains("Open-SessionLogFolder", text);
        Assert.Contains("Open-SecurityRoleMatrix", text);
    }

    [Fact]
    public void BuiltInModule_DoesNotRegisterExportSolution()
    {
        var commands = new BuiltInModule().GetCommands();

        Assert.DoesNotContain(commands, command => command.Name.Equals("Export-Solution", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task AddEnvironment_AddsEnvironmentAndPersistsConfiguration()
    {
        var output = new StringWriter();
        var configuration = new ToolsConfiguration();
        var runtime = CreateRuntime(configuration, new EnvironmentSession(), output, out var store);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Add-Environment -Name dev -ConnectionString AuthType=OAuth;Url=https://org.crm.dynamics.com;ClientId=app;RedirectUri=http://localhost;", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Single(configuration.Environments);
        Assert.Equal(1, store.SaveCount);
    }

    [Fact]
    public async Task UseEnvironment_WhenMissing_ReturnsOne()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), new EnvironmentSession(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Use-Environment -Name missing", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Environment 'missing' not found", output.ToString());
    }

    [Fact]
    public async Task UseEnvironment_WhenExists_SetsActiveEnvironment()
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
        var session = new EnvironmentSession();
        var runtime = CreateRuntime(configuration, session, output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Use-Environment -Name dev", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Equal("dev", session.ActiveEnvironmentName);
    }

    [Fact]
    public async Task ListEnvironment_ListsConfiguredEnvironments()
    {
        var output = new StringWriter();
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
        var runtime = CreateRuntime(configuration, session, output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("List-Environment", CancellationToken.None);

        Assert.Equal(0, exitCode);
        var text = output.ToString();
        Assert.Contains("* dev - https://org.crm.dynamics.com", text);
    }

    [Fact]
    public async Task ListEnvironment_CommandNotFound_ReturnsOne()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), new EnvironmentSession(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Get-Environment", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Command 'Get-Environment' not found.", output.ToString());
    }

    [Fact]
    public async Task GenerateEarlyBoundClasses_WithoutOut_ReturnsUsageError()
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
        var session = new EnvironmentSession();
        session.UseEnvironment("dev");
        var runtime = CreateRuntime(configuration, session, output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Generate-EarlyBoundClasses", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Generate-EarlyBoundClasses -Out <path>", output.ToString());
    }

    [Fact]
    public async Task GenerateEarlyBoundClasses_WhenToolMissing_ReturnsError()
    {
        var output = new StringWriter();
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
        var runtime = CreateRuntime(configuration, session, output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Generate-EarlyBoundClasses -Out .\\generated\\EarlyBound.cs -ToolPath missing-tool.exe -Force", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("CrmSvcUtil.exe was not found", output.ToString());
    }

    [Fact]
    public async Task RenewEarlyBoundClasses_UsesSavedProfileArguments()
    {
        var output = new StringWriter();
        var configuration = new ToolsConfiguration
        {
            EarlyBoundToolPath = "missing-tool.exe",
            Environments =
            [
                new EnvironmentDefinition
                {
                    Name = "dev",
                    ConnectionString = "AuthType=OAuth;Url=https://org.crm.dynamics.com;ClientId=app;RedirectUri=http://localhost;",
                    EarlyBoundGeneration = new EarlyBoundGenerationProfile
                    {
                        OutputFile = @".\generated\EarlyBound.cs"
                    }
                }
            ]
        };
        var session = new EnvironmentSession();
        session.UseEnvironment("dev");
        var runtime = CreateRuntime(configuration, session, output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Renew-EarlyBoundClasses", CancellationToken.None);

        Assert.Equal(1, exitCode);
        var text = output.ToString();
        Assert.DoesNotContain("Usage: Generate-EarlyBoundClasses", text);
        Assert.Contains("CrmSvcUtil.exe was not found", text);
    }

    [Fact]
    public async Task CompareMetadata_WithoutRequiredArguments_ReturnsUsageError()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), new EnvironmentSession(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Compare-Metadata", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Compare-Metadata", output.ToString());
    }

    [Fact]
    public async Task CompareMetadata_UnsupportedObjectType_ReturnsError()
    {
        var output = new StringWriter();
        var configuration = new ToolsConfiguration
        {
            Environments =
            [
                new EnvironmentDefinition { Name = "dev" },
                new EnvironmentDefinition { Name = "test" }
            ]
        };

        var runtime = CreateRuntime(configuration, new EnvironmentSession(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Compare-Metadata -Object pluginassembly -Name sample -Source dev -Target test", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Argument '-Object' must be one of:", output.ToString());
    }

    [Fact]
    public async Task CompareMetadata_SameEnvironment_ReturnsSuccessWithoutConnection()
    {
        var output = new StringWriter();
        var configuration = new ToolsConfiguration
        {
            Environments =
            [
                new EnvironmentDefinition { Name = "dev" }
            ]
        };

        var runtime = CreateRuntime(configuration, new EnvironmentSession(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Compare-Metadata -Object entity -Name account -Source dev -Target dev", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Contains("Source and target environments are the same", output.ToString());
    }

    [Theory]
    [InlineData("securityrole")]
    [InlineData("environmentvariable")]
    public async Task CompareMetadata_NewObjectTypes_SameEnvironment_AreSupported(string objectType)
    {
        var output = new StringWriter();
        var configuration = new ToolsConfiguration
        {
            Environments =
            [
                new EnvironmentDefinition { Name = "dev" }
            ]
        };

        var runtime = CreateRuntime(configuration, new EnvironmentSession(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync($"Compare-Metadata -Object {objectType} -Name sample -Source dev -Target dev", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Contains("Source and target environments are the same", output.ToString());
    }

    private static CommandRuntime CreateRuntime(
        ToolsConfiguration configuration,
        EnvironmentSession session,
        TextWriter output,
        out InMemoryConfigurationStore store)
    {
        store = new InMemoryConfigurationStore(configuration);

        return new CommandRuntime(
            session,
            configuration,
            store,
            new ThrowingConnectionFactory(),
            new EarlyBoundInspector(),
            output);
    }
}
