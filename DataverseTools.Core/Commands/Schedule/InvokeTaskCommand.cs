using DataverseTools.Core.Configuration;
using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Schedule;

public sealed class InvokeTaskCommand : IToolCommand, IArgumentValueCompletionProvider
{
    public string Name => "Invoke-Task";
    public string Description => "Executes a scheduled task immediately.";
    public string Usage => "Usage: Invoke-Task -Id <taskId>";
    public bool RequiresActiveEnvironment => false;

    [CommandArgument("Id", Required = true)]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var taskId, "Id");

        var task = ScheduledTaskUtilities.FindTaskById(context, taskId);
        if (task is null)
        {
            await context.Output.WriteLineAsync($"Task '{taskId}' was not found.");
            return 1;
        }

        var alreadyRunning = false;
        lock (context.ScheduledTaskSyncRoot)
        {
            if (task.Status.Equals(ScheduledTaskStatus.Running, StringComparison.OrdinalIgnoreCase))
            {
                alreadyRunning = true;
            }
            else
            {
                task.Status = ScheduledTaskStatus.Running;
                task.LastError = null;
            }
        }

        if (alreadyRunning)
        {
            await context.Output.WriteLineAsync($"Task '{task.Id}' is already running.");
            return 1;
        }

        await context.ConfigurationStore.SaveAsync(context.Configuration, cancellationToken);
        await context.Output.WriteLineAsync($"Task '{task.Id}' executing now.");

        var finishedAt = DateTimeOffset.UtcNow;
        var exitCode = await context.ExecuteCommandLineAsync(task.CommandLine, cancellationToken);

        lock (context.ScheduledTaskSyncRoot)
        {
            finishedAt = DateTimeOffset.UtcNow;
            task.LastRunUtc = finishedAt;
            task.LastExitCode = exitCode;
            task.LastError = exitCode == 0 ? null : $"Command returned exit code {exitCode}.";

            if (task.IntervalMinutes is > 0)
            {
                task.Status = ScheduledTaskStatus.Pending;
                task.RunAtUtc = finishedAt.AddMinutes(task.IntervalMinutes.Value);
            }
            else
            {
                task.Status = exitCode == 0 ? ScheduledTaskStatus.Completed : ScheduledTaskStatus.Failed;
            }
        }

        await context.ConfigurationStore.SaveAsync(context.Configuration, cancellationToken);
        await context.Output.WriteLineAsync($"Task '{task.Id}' finished with exit code {exitCode}.");
        return exitCode == 0 ? 0 : 1;
    }

    public IEnumerable<string> GetArgumentValueSuggestions(
        CommandContext context,
        string argumentName,
        IReadOnlyDictionary<string, string> assignedArguments,
        string? prefix)
    {
        _ = assignedArguments;
        _ = prefix;

        if (!argumentName.Equals("Id", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        lock (context.ScheduledTaskSyncRoot)
        {
            return context.Configuration.ScheduledTasks
                .Select(task => task.Id)
                .Where(taskId => !string.IsNullOrWhiteSpace(taskId))
                .ToArray();
        }
    }
}
