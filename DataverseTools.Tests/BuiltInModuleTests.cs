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
    public async Task GetCommand_ListsBuiltInCommands()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), new EnvironmentSession(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Get-Command", CancellationToken.None);

        Assert.Equal(0, exitCode);
        var text = output.ToString();
        Assert.Contains("Generate-EarlyBoundClasses", text);
        Assert.Contains("Renew-EarlyBoundClasses", text);
    }

    [Fact]
    public async Task AddEnvironment_AddsEnvironmentAndPersistsConfiguration()
    {
        var output = new StringWriter();
        var configuration = new ToolsConfiguration();
        var runtime = CreateRuntime(configuration, new EnvironmentSession(), output, out var store);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Add-Environment -Name dev -Url https://org.crm.dynamics.com", CancellationToken.None);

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
                    Name = "dev",
                    Url = "https://org.crm.dynamics.com"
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
    public async Task GenerateEarlyBoundClasses_WithoutOut_ReturnsUsageError()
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
                    Url = "https://org.crm.dynamics.com",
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
            Environments =
            [
                new EnvironmentDefinition
                {
                    Name = "dev",
                    Url = "https://org.crm.dynamics.com",
                    ConnectionString = "AuthType=OAuth;Url=https://org.crm.dynamics.com;ClientId=app;RedirectUri=http://localhost;",
                    EarlyBoundGeneration = new EarlyBoundGenerationProfile
                    {
                        OutputFile = @".\generated\EarlyBound.cs",
                        ToolPath = "missing-tool.exe"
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
