using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands.Core;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Tests;

public class InvokeBatchCommandTests
{
    [Fact]
    public async Task InvokeBatch_Success_ExecutesCommandsFromFile()
    {
        var output = new StringWriter();
        var scriptPath = Path.Combine(Path.GetTempPath(), $"dvt-batch-{Guid.NewGuid():N}.txt");
        await File.WriteAllLinesAsync(scriptPath,
        [
            "# comment",
            "",
            "Test-Success",
            "Test-Success"
        ]);

        try
        {
            var runtime = CreateRuntime(output, new BatchTestModule());

            var exitCode = await runtime.ExecuteAsync($"Invoke-Batch -Path \"{scriptPath}\"", CancellationToken.None);

            Assert.Equal(0, exitCode);
            var text = output.ToString();
            Assert.Contains("[1] Test-Success", text);
            Assert.Contains("[2] Test-Success", text);
            Assert.Contains("Batch summary: total=2, succeeded=2, failed=0", text);
        }
        finally
        {
            if (File.Exists(scriptPath))
            {
                File.Delete(scriptPath);
            }
        }
    }

    [Fact]
    public async Task InvokeBatch_MissingRequiredArgument_ReturnsUsageError()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output, new BatchTestModule());

        var exitCode = await runtime.ExecuteAsync("Invoke-Batch", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Invoke-Batch -Path <scriptPath>", output.ToString());
    }

    [Fact]
    public async Task InvokeBatch_FailFast_StopsOnFirstFailure()
    {
        var output = new StringWriter();
        var scriptPath = Path.Combine(Path.GetTempPath(), $"dvt-batch-{Guid.NewGuid():N}.txt");
        await File.WriteAllLinesAsync(scriptPath,
        [
            "Test-Success",
            "Test-Fail",
            "Test-Success"
        ]);

        try
        {
            var runtime = CreateRuntime(output, new BatchTestModule());

            var exitCode = await runtime.ExecuteAsync($"Invoke-Batch -Path \"{scriptPath}\"", CancellationToken.None);

            Assert.Equal(1, exitCode);
            var text = output.ToString();
            Assert.Contains("Batch stopped at step 2 with exit code 1.", text);
            Assert.DoesNotContain("[3] Test-Success", text);
        }
        finally
        {
            if (File.Exists(scriptPath))
            {
                File.Delete(scriptPath);
            }
        }
    }

    [Fact]
    public async Task InvokeBatch_ContinueOnError_ExecutesAllAndReturnsOneWhenAnyFail()
    {
        var output = new StringWriter();
        var scriptPath = Path.Combine(Path.GetTempPath(), $"dvt-batch-{Guid.NewGuid():N}.txt");
        await File.WriteAllLinesAsync(scriptPath,
        [
            "Test-Success",
            "Test-Fail",
            "Test-Success"
        ]);

        try
        {
            var runtime = CreateRuntime(output, new BatchTestModule());

            var exitCode = await runtime.ExecuteAsync($"Invoke-Batch -Path \"{scriptPath}\" -ContinueOnError true", CancellationToken.None);

            Assert.Equal(1, exitCode);
            var text = output.ToString();
            Assert.Contains("[3] Test-Success", text);
            Assert.Contains("Batch summary: total=3, succeeded=2, failed=1", text);
        }
        finally
        {
            if (File.Exists(scriptPath))
            {
                File.Delete(scriptPath);
            }
        }
    }

    [Fact]
    public async Task InvokeBatch_WhatIf_DoesNotExecuteCommands()
    {
        var output = new StringWriter();
        var scriptPath = Path.Combine(Path.GetTempPath(), $"dvt-batch-{Guid.NewGuid():N}.txt");
        await File.WriteAllLinesAsync(scriptPath,
        [
            "Test-Success",
            "Test-Fail"
        ]);

        try
        {
            var runtime = CreateRuntime(output, new BatchTestModule());

            var exitCode = await runtime.ExecuteAsync($"Invoke-Batch -Path \"{scriptPath}\" -WhatIf true", CancellationToken.None);

            Assert.Equal(0, exitCode);
            var text = output.ToString();
            Assert.Contains("[1] Test-Success", text);
            Assert.Contains("[2] Test-Fail", text);
            Assert.DoesNotContain("test-success-executed", text);
            Assert.DoesNotContain("test-fail-executed", text);
            Assert.Contains("WhatIf summary: total=2, executed=0, failed=0", text);
        }
        finally
        {
            if (File.Exists(scriptPath))
            {
                File.Delete(scriptPath);
            }
        }
    }

    private static CommandRuntime CreateRuntime(TextWriter output, IToolModule module)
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

        var runtime = new CommandRuntime(
            session,
            configuration,
            new InMemoryConfigurationStore(configuration),
            new FakeConnectionFactory(),
            new EarlyBoundInspector(),
            output);

        runtime.RegisterModule(module);
        return runtime;
    }

    private sealed class BatchTestModule : IToolModule
    {
        public IEnumerable<IToolCommand> GetCommands()
        {
            yield return new InvokeBatchCommand();
            yield return new TestSuccessCommand();
            yield return new TestFailCommand();
        }
    }

    private sealed class TestSuccessCommand : IToolCommand
    {
        public string Name => "Test-Success";
        public string Description => "Returns success.";
        public string Usage => "Usage: Test-Success";

        public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            await context.Output.WriteLineAsync("test-success-executed");
            return 0;
        }
    }

    private sealed class TestFailCommand : IToolCommand
    {
        public string Name => "Test-Fail";
        public string Description => "Returns failure.";
        public string Usage => "Usage: Test-Fail";

        public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            await context.Output.WriteLineAsync("test-fail-executed");
            return 1;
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
