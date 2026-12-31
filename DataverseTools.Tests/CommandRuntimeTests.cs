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
    public async Task ExecuteAsync_UnknownCommand_WithSingleFuzzyMatch_ExecutesMatchedCommand()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output: output);
        runtime.RegisterModule(new TestCommandModule("List-Environment", async (_, _, _) =>
        {
            await output.WriteLineAsync("fuzzy-command-executed");
            return 0;
        }));

        var exitCode = await runtime.ExecuteAsync("List-Environmnt", CancellationToken.None);

        Assert.Equal(0, exitCode);
        var text = output.ToString();
        Assert.Contains("Unknown command 'List-Environmnt'. Did you mean 'List-Environment'?", text);
        Assert.Contains("fuzzy-command-executed", text);
    }

    [Fact]
    public async Task ExecuteAsync_UnknownCommand_WithMultipleFuzzyMatches_SuggestsCommands()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output: output);
        runtime.RegisterModule(new TestCommandModule("List-Environment", (_, _, _) => Task.FromResult(0)));
        runtime.RegisterModule(new TestCommandModule("List-Command", (_, _, _) => Task.FromResult(0)));

        var exitCode = await runtime.ExecuteAsync("List", CancellationToken.None);

        Assert.Equal(1, exitCode);
        var text = output.ToString();
        Assert.Contains("Command 'List' not found.", text);
        Assert.Contains("Did you mean one of these?", text);
        Assert.Contains("List-Environment", text);
        Assert.Contains("List-Command", text);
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
                    ConnectionString = "AuthType=OAuth;Url=https://org.crm.dynamics.com;ClientId=app;RedirectUri=http://localhost;"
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
        runtime.RegisterModule(new TestCommandModule("List-Environment", (_, _, _) => Task.FromResult(0), requiresActiveEnvironment: false));

        var exitCode = await runtime.ExecuteAsync("List-Environment", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("Target environment:", output.ToString());
    }

    [Theory]
    [InlineData("\"hello world\"", "hello world")]
    [InlineData("'a \"quoted\" value'", "a \"quoted\" value")]
    [InlineData("'O''Brien folder'", "O'Brien folder")]
    [InlineData("O'Brien", "O'Brien")]
    public async Task ExecuteAsync_ParsesArgumentQuotes(string input, string expected)
    {
        var output = new StringWriter();
        string? capturedValue = null;
        var runtime = CreateRuntime(output: output);
        runtime.RegisterModule(new TestCommandModule("Invoke-Args", (_, arguments, _) =>
        {
            arguments.TryGetValue("Name", out capturedValue);
            return Task.FromResult(0);
        }));

        var exitCode = await runtime.ExecuteAsync($"Invoke-Args -Name {input}", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Equal(expected, capturedValue);
    }

    [Fact]
    public async Task ExecuteAsync_UnclosedSingleQuote_ReportsErrorWithoutRunningCommand()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output: output);
        runtime.RegisterModule(new TestCommandModule("Invoke-Args", (_, _, _) => Task.FromResult(0)));

        var exitCode = await runtime.ExecuteAsync("Invoke-Args -Name 'unclosed value", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Missing closing single quote", output.ToString());
    }

    [Fact]
    public async Task ExecuteAsync_LongRunningCommand_WritesProgressIndicator()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output: output, progressIndicatorInterval: TimeSpan.FromMilliseconds(20));
        runtime.RegisterModule(new TestCommandModule("Invoke-Long", async (_, _, cancellationToken) =>
        {
            await Task.Delay(70, cancellationToken);
            return 0;
        }));

        var exitCode = await runtime.ExecuteAsync("Invoke-Long", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Contains("Processing 'Invoke-Long'... elapsed", output.ToString());
    }

    [Fact]
    public async Task ExecuteAsync_OpenFastSearch_DoesNotWriteProgressIndicator()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output: output, progressIndicatorInterval: TimeSpan.FromMilliseconds(20));
        runtime.RegisterModule(new TestCommandModule("Open-FastSearch", async (_, _, cancellationToken) =>
        {
            await Task.Delay(70, cancellationToken);
            return 0;
        }, suppressProgressIndicator: true));

        var exitCode = await runtime.ExecuteAsync("Open-FastSearch", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("Processing 'Open-FastSearch'... elapsed", output.ToString());
    }

    [Fact]
    public async Task ExecuteAsync_OpenMetadataExplorer_DoesNotWriteProgressIndicator()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output: output, progressIndicatorInterval: TimeSpan.FromMilliseconds(20));
        runtime.RegisterModule(new TestCommandModule("Open-MetadataExplorer", async (_, _, cancellationToken) =>
        {
            await Task.Delay(70, cancellationToken);
            return 0;
        }, suppressProgressIndicator: true));

        var exitCode = await runtime.ExecuteAsync("Open-MetadataExplorer", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("Processing 'Open-MetadataExplorer'... elapsed", output.ToString());
    }

    [Fact]
    public async Task ExecuteAsync_WhenCanceled_ThrowsOperationCanceledException()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output: output);
        runtime.RegisterModule(new TestCommandModule("Invoke-Cancelable", async (_, _, cancellationToken) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            return 0;
        }));

        using var cancellationTokenSource = new CancellationTokenSource(TimeSpan.FromMilliseconds(20));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            runtime.ExecuteAsync("Invoke-Cancelable", cancellationTokenSource.Token));
    }

    [Fact]
    public async Task ExecuteAsync_AttributeValidation_RequiredArgumentMissing_ReturnsOne()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output: output);
        runtime.RegisterModule(new AttributeValidationModule());

        var exitCode = await runtime.ExecuteAsync("Validate-Args", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Validate-Args -Count <number>", output.ToString());
    }

    [Fact]
    public async Task ExecuteAsync_AttributeValidation_TypeAndRangeApplied_ReturnsOne()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output: output);
        runtime.RegisterModule(new AttributeValidationModule());

        var typeExitCode = await runtime.ExecuteAsync("Validate-Args -Count abc", CancellationToken.None);
        Assert.Equal(1, typeExitCode);
        Assert.Contains("must be Int32", output.ToString());

        output.GetStringBuilder().Clear();

        var rangeExitCode = await runtime.ExecuteAsync("Validate-Args -Count 0", CancellationToken.None);
        Assert.Equal(1, rangeExitCode);
        Assert.Contains("must be >= 1", output.ToString());
    }

    [Fact]
    public async Task ExecuteAsync_AttributeValidation_AllowsCustomValidation()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output: output);
        runtime.RegisterModule(new AttributeValidationModule());

        var exitCode = await runtime.ExecuteAsync("Validate-Args -Count 3", CancellationToken.None);

        Assert.Equal(7, exitCode);
        Assert.Contains("custom-validation-ran", output.ToString());
    }

    [Fact]
    public async Task ExecuteAsync_AttributeValidation_OverrideSupportsAdditionalArguments()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output: output);
        runtime.RegisterModule(new OverrideValidationModule());

        var missingExtraExitCode = await runtime.ExecuteAsync("Validate-Override -Base alpha", CancellationToken.None);
        Assert.Equal(1, missingExtraExitCode);
        Assert.Contains("Usage: Validate-Override -Base <text> -Extra <number>", output.ToString());

        output.GetStringBuilder().Clear();

        var invalidExtraExitCode = await runtime.ExecuteAsync("Validate-Override -Base alpha -Extra zero", CancellationToken.None);
        Assert.Equal(1, invalidExtraExitCode);
        Assert.Contains("Argument '-Extra' must be Int32", output.ToString());

        output.GetStringBuilder().Clear();

        var successExitCode = await runtime.ExecuteAsync("Validate-Override -Base alpha -Extra 2", CancellationToken.None);
        Assert.Equal(0, successExitCode);
        Assert.Contains("override-validation-ran", output.ToString());
    }

    private static CommandRuntime CreateRuntime(
        ToolsConfiguration? configuration = null,
        EnvironmentSession? session = null,
        TextWriter? output = null,
        TimeSpan? progressIndicatorInterval = null)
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
                output,
                progressIndicatorInterval);
    }

    private sealed class AttributeValidationModule : IToolModule
    {
        public IEnumerable<IToolCommand> GetCommands()
        {
            yield return new AttributeValidationCommand();
        }
    }

    private sealed class OverrideValidationModule : IToolModule
    {
        public IEnumerable<IToolCommand> GetCommands()
        {
            yield return new DerivedValidationCommand();
        }
    }

    private sealed class AttributeValidationCommand : IToolCommand
    {
        public string Name => "Validate-Args";
        public string Description => "Test command for attribute validation.";
        public string Usage => "Usage: Validate-Args -Count <number>";

        [CommandArgument("Count", Required = true, ValueType = typeof(int), Min = 1, Max = 5)]
        public Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            return ExecuteCoreAsync(context);
        }

        private static async Task<int> ExecuteCoreAsync(CommandContext context)
        {
            await context.Output.WriteLineAsync("custom-validation-ran");
            return 7;
        }
    }

    private abstract class BaseValidationCommand : IToolCommand
    {
        public abstract string Name { get; }
        public abstract string Description { get; }
        public abstract string Usage { get; }

        [CommandArgument("Base", Required = true)]
        public virtual Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            return Task.FromResult(0);
        }
    }

    private sealed class DerivedValidationCommand : BaseValidationCommand
    {
        public override string Name => "Validate-Override";
        public override string Description => "Test command for override attribute validation.";
        public override string Usage => "Usage: Validate-Override -Base <text> -Extra <number>";

        [CommandArgument("Extra", Required = true, ValueType = typeof(int), Min = 1)]
        public override async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            var baseResult = await base.ExecuteAsync(context, arguments, cancellationToken);
            if (baseResult != 0)
            {
                return baseResult;
            }

            await context.Output.WriteLineAsync("override-validation-ran");
            return 0;
        }
    }
}
