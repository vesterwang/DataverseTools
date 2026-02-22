using DataverseTools.Core.Configuration;

namespace DataverseTools.Core.Runtime;

internal sealed class ScheduledTaskWorker(
    CommandContext context,
    TimeSpan pollInterval,
    CancellationToken applicationCancellationToken) : IAsyncDisposable
{
    private readonly CancellationTokenSource workerCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(applicationCancellationToken);
    private readonly SemaphoreSlim executionLock = new(1, 1);
    private Task? workerTask;

    public void Start()
    {
        workerTask ??= Task.Run(() => RunAsync(workerCancellationTokenSource.Token), workerCancellationTokenSource.Token);
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await ExecuteDueTasksAsync(cancellationToken);
            await Task.Delay(pollInterval, cancellationToken);
        }
    }

    private async Task ExecuteDueTasksAsync(CancellationToken cancellationToken)
    {
        ScheduledTaskDefinition[] dueTasks;
        lock (context.ScheduledTaskSyncRoot)
        {
            var now = DateTimeOffset.UtcNow;
            dueTasks = context.Configuration.ScheduledTasks
                .Where(task => task.Status.Equals(ScheduledTaskStatus.Pending, StringComparison.OrdinalIgnoreCase)
                    && task.RunAtUtc <= now)
                .OrderBy(task => task.RunAtUtc)
                .ToArray();
        }

        if (dueTasks.Length == 0)
        {
            return;
        }

        await executionLock.WaitAsync(cancellationToken);
        try
        {
            foreach (var task in dueTasks)
            {
                cancellationToken.ThrowIfCancellationRequested();

                lock (context.ScheduledTaskSyncRoot)
                {
                    if (!task.Status.Equals(ScheduledTaskStatus.Pending, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    task.Status = ScheduledTaskStatus.Running;
                    task.LastError = null;
                }

                await context.ConfigurationStore.SaveAsync(context.Configuration, cancellationToken);
                await context.Output.WriteLineAsync($"Scheduled task '{task.Id}' started.");

                var finishedAt = DateTimeOffset.UtcNow;
                var exitCode = 1;

                try
                {
                    exitCode = await context.ExecuteCommandLineAsync(task.CommandLine, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    lock (context.ScheduledTaskSyncRoot)
                    {
                        task.Status = ScheduledTaskStatus.Failed;
                        task.LastRunUtc = finishedAt;
                        task.LastExitCode = 1;
                        task.LastError = exception.Message;
                    }

                    await context.ConfigurationStore.SaveAsync(context.Configuration, cancellationToken);
                    await context.Output.WriteLineAsync($"Scheduled task '{task.Id}' failed: {exception.Message}");
                    continue;
                }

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
                await context.Output.WriteLineAsync($"Scheduled task '{task.Id}' finished with exit code {exitCode}.");
            }
        }
        finally
        {
            executionLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        workerCancellationTokenSource.Cancel();

        if (workerTask is not null)
        {
            try
            {
                await workerTask;
            }
            catch (OperationCanceledException)
            {
            }
        }

        workerCancellationTokenSource.Dispose();
        executionLock.Dispose();
    }
}