using DataverseTools.Core.Configuration;
using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Schedule;

public sealed class CancelTaskCommand : IToolCommand, IArgumentValueCompletionProvider
{
    public string Name => "Cancel-Task";
    public string Description => "Cancels a scheduled task so it will not run again.";
    public string Usage => "Usage: Cancel-Task -Id <taskId>";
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

        lock (context.ScheduledTaskSyncRoot)
        {
            if (task.Status.Equals(ScheduledTaskStatus.Canceled, StringComparison.OrdinalIgnoreCase))
            {
                task.LastError ??= "Task was canceled.";
            }
            else
            {
                task.Status = ScheduledTaskStatus.Canceled;
                task.LastError = "Task was canceled.";
            }
        }

        await context.ConfigurationStore.SaveAsync(context.Configuration, cancellationToken);
        await context.Output.WriteLineAsync($"Task '{task.Id}' canceled.");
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
