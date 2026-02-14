using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using DataverseTools.Tests.TestDoubles;

namespace DataverseTools.Tests;

public class CommandRuntimeTests
{
    [Fact]
    public async Task ExecuteAsync_UnknownCommand_WritesErrorAndReturnsOne()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output: output);

        var exitCode = await runtime.ExecuteAsync("Missing-Command", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Unknown command 'Missing-Command'", output.ToString());
    }

    [Fact]
    public async Task ExecuteAsync_TargetingCommand_WritesNotSelectedBanner()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output: output);
        runtime.RegisterModule(new TestCommandModule("Invoke-Target", (_, _, _) => Task.FromResult(0)));

        var exitCode = await runtime.ExecuteAsync("Invoke-Target", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Contains("Target environment: <not selected>", output.ToString());
    }

    [Fact]
    public async Task ExecuteAsync_TargetingCommand_WritesActiveEnvironmentBanner()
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
        var runtime = CreateRuntime(configuration, session, output);
        runtime.RegisterModule(new TestCommandModule("Invoke-Target", (_, _, _) => Task.FromResult(0)));

        var exitCode = await runtime.ExecuteAsync("Invoke-Target", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Contains("Target environment: dev (https://org.crm.dynamics.com)", output.ToString());
    }

    [Fact]
    public async Task ExecuteAsync_NonTargetingCommand_DoesNotWriteBanner()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output: output);
        runtime.RegisterModule(new TestCommandModule("Get-Environment", (_, _, _) => Task.FromResult(0)));

        var exitCode = await runtime.ExecuteAsync("Get-Environment", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("Target environment:", output.ToString());
    }

    [Fact]
    public async Task ExecuteAsync_ParsesQuotedArgumentValue()
    {
        var output = new StringWriter();
        string? capturedValue = null;
        var runtime = CreateRuntime(output: output);
        runtime.RegisterModule(new TestCommandModule("Invoke-Args", (_, arguments, _) =>
        {
            arguments.TryGetValue("Name", out capturedValue);
            return Task.FromResult(0);
        }));

        var exitCode = await runtime.ExecuteAsync("Invoke-Args -Name \"hello world\"", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Equal("hello world", capturedValue);
    }

    private static CommandRuntime CreateRuntime(
        ToolsConfiguration? configuration = null,
        EnvironmentSession? session = null,
        TextWriter? output = null)
    {
        configuration ??= new ToolsConfiguration();
        session ??= new EnvironmentSession();
        output ??= TextWriter.Null;

        return new CommandRuntime(
            session,
            configuration,
            new InMemoryConfigurationStore(configuration),
            new ThrowingConnectionFactory(),
            new EarlyBoundInspector(),
            output);
    }
}
