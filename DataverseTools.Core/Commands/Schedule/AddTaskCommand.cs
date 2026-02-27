using DataverseTools.Core.Configuration;
using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Schedule;

public sealed class AddTaskCommand : IToolCommand, IArgumentValueCompletionProvider
{
    public string Name => "Add-Task";
    public string Description => "Schedules a command to run in the background.";
    public string Usage => "Usage: Add-Task -Command <commandLine> [-Name <taskName>] [-RunAt <dateTime>] [-DelaySeconds <seconds>] [-IntervalMinutes <minutes>]";
    public bool RequiresActiveEnvironment => false;

    [CommandArgument("Command", Required = true)]
    [CommandArgument("Name")]
    [CommandArgument("RunAt")]
    [CommandArgument("DelaySeconds", ValueType = typeof(int), Min = 0)]
    [CommandArgument("IntervalMinutes", ValueType = typeof(int), Min = 1)]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var commandLine, "Command");
        arguments.TryGetValue<string>(out var taskName, "Name");
        var hasRunAt = arguments.TryGetValue<string>(out var runAtText, "RunAt");
        var hasDelaySeconds = arguments.TryGetValue<int>(out var delaySeconds, "DelaySeconds");
        var hasIntervalMinutes = arguments.TryGetValue<int>(out var intervalMinutes, "IntervalMinutes");
        DateTimeOffset parsedRunAt = default;

        if (hasRunAt && hasDelaySeconds)
        {
            await context.Output.WriteLineAsync("Specify either -RunAt or -DelaySeconds, not both.");
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        if (hasRunAt && !DateTimeOffset.TryParse(runAtText, out parsedRunAt))
        {
            await context.Output.WriteLineAsync($"Invalid '-RunAt' value '{runAtText}'.");
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        var commandName = ScheduledTaskUtilities.GetCommandName(commandLine);
        if (string.IsNullOrWhiteSpace(commandName))
        {
            await context.Output.WriteLineAsync("'-Command' must contain a command name.");
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        if (!context.IsCommandRegistered(commandName))
        {
            await context.Output.WriteLineAsync($"Command '{commandName}' is not registered and cannot be scheduled.");
            return 1;
        }

        var now = DateTimeOffset.UtcNow;
        var runAtUtc = hasRunAt
            ? parsedRunAt.ToUniversalTime()
            : hasDelaySeconds
                ? now.AddSeconds(delaySeconds)
                : now;

        var task = new ScheduledTaskDefinition
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = taskName,
            CommandLine = commandLine,
            RunAtUtc = runAtUtc,
            IntervalMinutes = hasIntervalMinutes ? intervalMinutes : null,
            Status = ScheduledTaskStatus.Pending,
            CreatedUtc = now,
            LastRunUtc = null,
            LastExitCode = null,
            LastError = null
        };

        lock (context.ScheduledTaskSyncRoot)
        {
            context.Configuration.ScheduledTasks.Add(task);
        }

        await context.ConfigurationStore.SaveAsync(context.Configuration, cancellationToken);
        await context.Output.WriteLineAsync($"Task '{task.Id}' scheduled for {task.RunAtUtc:O}.");
        return 0;
    }

    public IEnumerable<string> GetArgumentValueSuggestions(
        CommandContext context,
        string argumentName,
        IReadOnlyDictionary<string, string> assignedArguments,
        string? prefix)
    {
        _ = assignedArguments;
        _ = prefix;

        if (!argumentName.Equals("Name", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        lock (context.ScheduledTaskSyncRoot)
        {
            return context.Configuration.ScheduledTasks
                .Select(task => task.Name)
                .Where(taskName => !string.IsNullOrWhiteSpace(taskName))
                .Cast<string>()
                .ToArray();
        }
    }
}
