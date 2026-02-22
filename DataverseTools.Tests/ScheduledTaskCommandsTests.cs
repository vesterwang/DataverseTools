using DataverseTools.Core.Commands;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using DataverseTools.Tests.TestDoubles;

namespace DataverseTools.Tests;

public class ScheduledTaskCommandsTests
{
    [Fact]
    public async Task AddTask_Success_PersistsTask()
    {
        var output = new StringWriter();
        var configuration = new ToolsConfiguration();
        var runtime = CreateRuntime(configuration, output, out var store);
        runtime.RegisterModule(new BuiltInModule());
        runtime.RegisterModule(new TestCommandModule("Test-Work", (_, _, _) => Task.FromResult(0)));

        var exitCode = await runtime.ExecuteAsync("Add-Task -Command Test-Work -DelaySeconds 30", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Single(configuration.ScheduledTasks);
        Assert.Equal("Test-Work", configuration.ScheduledTasks[0].CommandLine);
        Assert.Equal(ScheduledTaskStatus.Pending, configuration.ScheduledTasks[0].Status);
        Assert.Equal(1, store.SaveCount);
    }

    [Fact]
    public async Task AddTask_MissingRequiredArgument_ReturnsUsageError()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Add-Task", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Add-Task -Command <commandLine>", output.ToString());
    }

    [Fact]
    public async Task AddTask_UnknownCommand_ReturnsError()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(new ToolsConfiguration(), output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Add-Task -Command Missing-Command", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("is not registered and cannot be scheduled", output.ToString());
    }

    [Fact]
    public async Task CancelTask_SetsCanceledStatus()
    {
        var output = new StringWriter();
        var configuration = new ToolsConfiguration
        {
            ScheduledTasks =
            [
                new ScheduledTaskDefinition
                {
                    Id = "task1",
                    CommandLine = "Test-Work",
                    Status = ScheduledTaskStatus.Pending,
                    RunAtUtc = DateTimeOffset.UtcNow
                }
            ]
        };

        var runtime = CreateRuntime(configuration, output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Cancel-Task -Id task1", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Equal(ScheduledTaskStatus.Canceled, configuration.ScheduledTasks[0].Status);
    }

    [Fact]
    public async Task InvokeTask_ExecutesCommandAndCompletesTask()
    {
        var output = new StringWriter();
        var executionCount = 0;
        var configuration = new ToolsConfiguration
        {
            ScheduledTasks =
            [
                new ScheduledTaskDefinition
                {
                    Id = "task2",
                    CommandLine = "Test-Work",
                    Status = ScheduledTaskStatus.Pending,
                    RunAtUtc = DateTimeOffset.UtcNow
                }
            ]
        };

        var runtime = CreateRuntime(configuration, output, out _);
        runtime.RegisterModule(new BuiltInModule());
        runtime.RegisterModule(new TestCommandModule("Test-Work", (_, _, _) =>
        {
            executionCount++;
            return Task.FromResult(0);
        }));

        var exitCode = await runtime.ExecuteAsync("Invoke-Task -Id task2", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Equal(1, executionCount);
        Assert.Equal(ScheduledTaskStatus.Completed, configuration.ScheduledTasks[0].Status);
        Assert.Equal(0, configuration.ScheduledTasks[0].LastExitCode);
    }

    [Fact]
    public async Task RemoveTask_RemovesTaskDefinition()
    {
        var output = new StringWriter();
        var configuration = new ToolsConfiguration
        {
            ScheduledTasks =
            [
                new ScheduledTaskDefinition
                {
                    Id = "task3",
                    CommandLine = "Test-Work",
                    Status = ScheduledTaskStatus.Pending,
                    RunAtUtc = DateTimeOffset.UtcNow
                }
            ]
        };

        var runtime = CreateRuntime(configuration, output, out _);
        runtime.RegisterModule(new BuiltInModule());

        var exitCode = await runtime.ExecuteAsync("Remove-Task -Id task3", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Empty(configuration.ScheduledTasks);
    }

    [Fact]
    public async Task ScheduledTaskWorker_ExecutesDueTaskInBackground()
    {
        var output = new StringWriter();
        var configuration = new ToolsConfiguration();
        var commandExecuted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var runtime = CreateRuntime(
            configuration,
            output,
            out _,
            enableScheduledTaskWorker: true,
            scheduledTaskPollInterval: TimeSpan.FromMilliseconds(25));

        runtime.RegisterModule(new BuiltInModule());
        runtime.RegisterModule(new TestCommandModule("Test-Background", (_, _, _) =>
        {
            commandExecuted.TrySetResult(true);
            return Task.FromResult(0);
        }));

        var addExitCode = await runtime.ExecuteAsync("Add-Task -Command Test-Background -DelaySeconds 0", CancellationToken.None);
        Assert.Equal(0, addExitCode);

        var completed = await Task.WhenAny(commandExecuted.Task, Task.Delay(2000, CancellationToken.None));
        Assert.Same(commandExecuted.Task, completed);
        Assert.True(await commandExecuted.Task);

        Assert.Single(configuration.ScheduledTasks);
        var statusReached = await WaitForAsync(
            () => configuration.ScheduledTasks[0].Status.Equals(ScheduledTaskStatus.Completed, StringComparison.OrdinalIgnoreCase),
            TimeSpan.FromSeconds(2));
        Assert.True(statusReached);
    }

    private static CommandRuntime CreateRuntime(
        ToolsConfiguration configuration,
        TextWriter output,
        out InMemoryConfigurationStore store,
        bool enableScheduledTaskWorker = false,
        TimeSpan? scheduledTaskPollInterval = null)
    {
        store = new InMemoryConfigurationStore(configuration);

        return new CommandRuntime(
            new EnvironmentSession(),
            configuration,
            store,
            new ThrowingConnectionFactory(),
            new EarlyBoundInspector(),
            output,
            enableScheduledTaskWorker: enableScheduledTaskWorker,
            scheduledTaskPollInterval: scheduledTaskPollInterval);
    }

    private static async Task<bool> WaitForAsync(Func<bool> predicate, TimeSpan timeout)
    {
        var start = DateTimeOffset.UtcNow;
        while (DateTimeOffset.UtcNow - start < timeout)
        {
            if (predicate())
            {
                return true;
            }

            await Task.Delay(25);
        }

        return predicate();
    }

    private sealed class TestCommandModule(string commandName, Func<CommandContext, IReadOnlyDictionary<string, string>, CancellationToken, Task<int>> execute) : IToolModule
    {
        public IEnumerable<IToolCommand> GetCommands()
        {
            yield return new TestCommand(commandName, execute);
        }
    }

    private sealed class TestCommand(string commandName, Func<CommandContext, IReadOnlyDictionary<string, string>, CancellationToken, Task<int>> execute) : IToolCommand
    {
        public string Name => commandName;
        public string Description => "Test command";
        public string Usage => $"Usage: {commandName}";

        public Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            return execute(context, arguments, cancellationToken);
        }
    }
}