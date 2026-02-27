using DataverseTools.Core.Configuration;
using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Schedule;

public sealed class GetTaskCommand : IToolCommand, IArgumentValueCompletionProvider
{
    public string Name => "Get-Task";
    public string Description => "Lists scheduled tasks and their current status.";
    public string Usage => "Usage: Get-Task [-Id <taskId>] [-Status <Pending|Running|Completed|Canceled|Failed>]";
    public bool RequiresActiveEnvironment => false;

    [CommandArgument("Id")]
    [CommandArgument("Status")]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var taskId, "Id");
        var hasStatus = arguments.TryGetValue<string>(out var statusFilter, "Status");

        if (hasStatus && !ScheduledTaskUtilities.IsKnownStatus(statusFilter))
        {
            await context.Output.WriteLineAsync($"Invalid '-Status' value '{statusFilter}'.");
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        ScheduledTaskDefinition[] tasks;
        lock (context.ScheduledTaskSyncRoot)
        {
            tasks = context.Configuration.ScheduledTasks
                .OrderBy(task => task.RunAtUtc)
                .ToArray();
        }

        if (!string.IsNullOrWhiteSpace(taskId))
        {
            tasks = tasks
                .Where(task => task.Id.Equals(taskId, StringComparison.OrdinalIgnoreCase))
                .ToArray();
        }

        if (hasStatus)
        {
            tasks = tasks
                .Where(task => task.Status.Equals(statusFilter, StringComparison.OrdinalIgnoreCase))
                .ToArray();
        }

        if (tasks.Length == 0)
        {
            await context.Output.WriteLineAsync("No scheduled tasks found.");
            return 0;
        }

        await context.Output.WriteLineAsync($"Scheduled tasks: {tasks.Length}");
        foreach (var task in tasks)
        {
            var taskName = string.IsNullOrWhiteSpace(task.Name) ? "<none>" : task.Name;
            var interval = task.IntervalMinutes is > 0 ? $"{task.IntervalMinutes.Value}m" : "<none>";
            var lastRun = task.LastRunUtc?.ToString("O") ?? "<never>";
            var lastExitCode = task.LastExitCode?.ToString() ?? "<none>";
            await context.Output.WriteLineAsync($"- {task.Id} [{task.Status}] name={taskName} runAt={task.RunAtUtc:O} interval={interval} lastRun={lastRun} lastExitCode={lastExitCode}");
            await context.Output.WriteLineAsync($"  command: {task.CommandLine}");
            if (!string.IsNullOrWhiteSpace(task.LastError))
            {
                await context.Output.WriteLineAsync($"  error: {task.LastError}");
            }
        }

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

        if (argumentName.Equals("Status", StringComparison.OrdinalIgnoreCase))
        {
            return ScheduledTaskStatus.All;
        }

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
