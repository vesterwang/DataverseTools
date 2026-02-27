using DataverseTools.Core.Configuration;
using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Schedule;

public sealed class RemoveTaskCommand : IToolCommand, IArgumentValueCompletionProvider
{
    public string Name => "Remove-Task";
    public string Description => "Removes a scheduled task definition.";
    public string Usage => "Usage: Remove-Task -Id <taskId>";
    public bool RequiresActiveEnvironment => false;

    [CommandArgument("Id", Required = true)]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var taskId, "Id");

        var removed = false;
        lock (context.ScheduledTaskSyncRoot)
        {
            var task = context.Configuration.ScheduledTasks
                .FirstOrDefault(candidate => candidate.Id.Equals(taskId, StringComparison.OrdinalIgnoreCase));

            if (task is not null && !task.Status.Equals(ScheduledTaskStatus.Running, StringComparison.OrdinalIgnoreCase))
            {
                removed = context.Configuration.ScheduledTasks.Remove(task);
            }
        }

        if (!removed)
        {
            await context.Output.WriteLineAsync($"Task '{taskId}' was not found or is currently running.");
            return 1;
        }

        await context.ConfigurationStore.SaveAsync(context.Configuration, cancellationToken);
        await context.Output.WriteLineAsync($"Task '{taskId}' removed.");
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
