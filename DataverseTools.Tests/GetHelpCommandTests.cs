using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using DataverseTools.Tests.TestDoubles;
using DataverseTools.Core.Commands;

namespace DataverseTools.Tests;

public class GetHelpCommandTests
{
    [Fact]
    public async Task ExecuteAsync_MissingName_PrintsUsageAndReturnsOne()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Get-Help", CancellationToken.None);

        Assert.Equal(1, exitCode);
        var text = output.ToString();
        Assert.Contains("Usage: Get-Help", text);
        Assert.Contains("-Name <Verb-Noun>", text);
    }

    [Fact]
    public async Task ExecuteAsync_CommandNotFound_PrintsErrorAndReturnsOne()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Get-Help -Name Missing-Command", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Command 'Missing-Command' not found", output.ToString());
    }

    [Fact]
    public async Task ExecuteAsync_KnownCommand_PrintsDetailsAndReturnsZero()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Get-Help -Name List-Command", CancellationToken.None);

        Assert.Equal(0, exitCode);
        var text = output.ToString();
        Assert.Contains("Name: List-Command", text);
        Assert.Contains("Usage: List-Command", text);
        Assert.DoesNotContain("Aliases:", text);
        Assert.DoesNotContain("Target environment:", text);
    }

    [Fact]
    public async Task ExecuteAsync_CommandWithAlias_PrintsAliasesAndReturnsZero()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Get-Help -Name Clear-Console", CancellationToken.None);

        Assert.Equal(0, exitCode);
        var text = output.ToString();
        Assert.Contains("Name: Clear-Console", text);
        Assert.Contains("Aliases: Clear", text);
    }

    [Fact]
    public async Task ExecuteAsync_AliasName_ResolvesCommandAndReturnsZero()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Get-Help -Name Clear", CancellationToken.None);

        Assert.Equal(0, exitCode);
        var text = output.ToString();
        Assert.Contains("Name: Clear-Console", text);
        Assert.Contains("Aliases: Clear", text);
    }

    private static CommandRuntime CreateRuntime(StringWriter output)
    {
        var configuration = new ToolsConfiguration();
        var session = new EnvironmentSession();
        return new CommandRuntime(
            session,
            configuration,
            new InMemoryConfigurationStore(configuration),
            new ThrowingConnectionFactory(),
            new EarlyBoundInspector(),
            output);
    }
}
