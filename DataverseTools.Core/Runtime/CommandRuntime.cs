using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Abstractions;
using System.Diagnostics;

namespace DataverseTools.Core.Runtime;

public sealed class CommandRuntime : IAsyncDisposable
{
    private static readonly HashSet<string> NonTargetingCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "Get-Command",
        "Get-Environment",
        "Add-Environment",
        "Use-Environment",
        "Compare-Metadata",
        "Deploy-Solution",
        "Invoke-Batch",
        "Add-Task",
        "Get-Task",
        "Cancel-Task",
        "Invoke-Task",
        "Remove-Task"
    };

    private static readonly HashSet<string> NoProgressIndicatorCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "Open-FastSearch",
        "Open-MetadataExplorer"
    };

    private readonly Dictionary<string, IToolCommand> commands = new(StringComparer.OrdinalIgnoreCase);
    private readonly CommandContext context;
    private readonly HashSet<string> disabledCommands;
    private readonly TimeSpan progressIndicatorInterval;
    private readonly ScheduledTaskWorker? scheduledTaskWorker;

    public CommandRuntime(
        EnvironmentSession session,
        ToolsConfiguration configuration,
        IConfigurationStore configurationStore,
        IConnectionFactory connectionFactory,
        EarlyBoundInspector earlyBoundInspector,
        TextWriter output,
        TimeSpan? progressIndicatorInterval = null,
        bool enableScheduledTaskWorker = false,
        TimeSpan? scheduledTaskPollInterval = null,
        CancellationToken? applicationCancellationToken = null)
    {
        context = new CommandContext(
            session,
            configuration,
            configurationStore,
            connectionFactory,
            earlyBoundInspector,
            output);

        disabledCommands = new HashSet<string>(configuration.DisabledCommands, StringComparer.OrdinalIgnoreCase);
        this.progressIndicatorInterval = progressIndicatorInterval ?? TimeSpan.FromSeconds(10);
        context.UnregisterCommandHandler = TryUnregisterCommand;
        context.IsCommandRegisteredHandler = IsCommandRegistered;
        context.ExecuteCommandLineHandler = ExecuteAsync;

        if (enableScheduledTaskWorker)
        {
            scheduledTaskWorker = new ScheduledTaskWorker(
                context,
                scheduledTaskPollInterval ?? TimeSpan.FromSeconds(1),
                applicationCancellationToken ?? CancellationToken.None);
            scheduledTaskWorker.Start();
        }
    }

    public IReadOnlyCollection<IToolCommand> RegisteredCommands => commands.Values;

    public void RegisterModule(IToolModule module)
    {
        foreach (var command in module.GetCommands())
        {
            if (disabledCommands.Contains(command.Name))
            {
                continue;
            }

            commands[command.Name] = command;
        }

        context.Commands = commands.Values.ToArray();
    }

    private bool TryUnregisterCommand(string commandName)
    {
        var removed = commands.Remove(commandName);
        if (removed)
        {
            context.Commands = commands.Values.ToArray();
        }

        return removed;
    }

    private bool IsCommandRegistered(string commandName)
    {
        return commands.ContainsKey(commandName);
    }

    public async Task<int> ExecuteAsync(string commandLine, CancellationToken cancellationToken)
    {
        var parseResult = Parse(commandLine);
        if (parseResult is null)
        {
            return 0;
        }

        var resolvedCommandName = parseResult.Value.commandName;
        if (!commands.TryGetValue(resolvedCommandName, out var command))
        {
            var matches = FuzzyCommandMatcher.FindMatches(resolvedCommandName, commands.Keys);
            if (matches.Count == 1)
            {
                resolvedCommandName = matches[0];
                command = commands[resolvedCommandName];
                await context.Output.WriteLineAsync($"Command '{parseResult.Value.commandName}' not found. Using '{resolvedCommandName}'.");
            }
            else if (matches.Count > 1)
            {
                await context.Output.WriteLineAsync($"Command '{parseResult.Value.commandName}' not found.");
                await context.Output.WriteLineAsync("Did you mean one of these?");
                foreach (var match in matches)
                {
                    await context.Output.WriteLineAsync($"  {match}");
                }

                return 1;
            }
            else
            {
                await context.Output.WriteLineAsync($"Unknown command '{parseResult.Value.commandName}'. Run Get-Command to list available commands.");
                return 1;
            }
        }

        try
        {
            if (!CommandArgumentValidator.TryValidate(command, parseResult.Value.arguments, out var validationError))
            {
                await context.Output.WriteLineAsync(validationError!);
                return 1;
            }

            await WriteTargetEnvironmentAsync(resolvedCommandName);

            if (NoProgressIndicatorCommands.Contains(resolvedCommandName))
            {
                return await command.ExecuteAsync(context, parseResult.Value.arguments, cancellationToken);
            }

            return await ExecuteWithProgressIndicatorAsync(
                resolvedCommandName,
                () => command.ExecuteAsync(context, parseResult.Value.arguments, cancellationToken),
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            await context.Output.WriteLineAsync($"Command failed: {exception.Message}");
            return 1;
        }
    }

    private async Task WriteTargetEnvironmentAsync(string commandName)
    {
        if (NonTargetingCommands.Contains(commandName))
        {
            return;
        }

        var environment = context.GetActiveEnvironment();
        if (environment is null)
        {
            await context.Output.WriteLineAsync("Target environment: <not selected>");
            return;
        }

        await context.Output.WriteLineAsync($"Target environment: {environment.Name} ({environment.GetDisplayUrl()})");
    }

    private async Task<int> ExecuteWithProgressIndicatorAsync(string commandName, Func<Task<int>> executeCommand, CancellationToken cancellationToken)
    {
        using var progressCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var progressTask = WriteProgressIndicatorAsync(commandName, progressCts.Token);

        try
        {
            return await executeCommand();
        }
        finally
        {
            progressCts.Cancel();
            try
            {
                await progressTask;
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    private async Task WriteProgressIndicatorAsync(string commandName, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        while (true)
        {
            await Task.Delay(progressIndicatorInterval, cancellationToken);
            var elapsedSeconds = Math.Floor(stopwatch.Elapsed.TotalSeconds);
            await context.Output.WriteLineAsync($"Processing '{commandName}'... elapsed {elapsedSeconds:0}s");
        }
    }

    private static (string commandName, Dictionary<string, string> arguments)? Parse(string commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
        {
            return null;
        }

        var tokens = Tokenize(commandLine);
        if (tokens.Count == 0)
        {
            return null;
        }

        var commandName = tokens[0];
        var arguments = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        for (var tokenIndex = 1; tokenIndex < tokens.Count; tokenIndex++)
        {
            var token = tokens[tokenIndex];
            if (!token.StartsWith('-'))
            {
                continue;
            }

            var key = token.TrimStart('-');
            var value = "true";
            if (tokenIndex + 1 < tokens.Count && !tokens[tokenIndex + 1].StartsWith('-'))
            {
                value = tokens[tokenIndex + 1];
                tokenIndex++;
            }

            arguments[key] = value;
        }

        return (commandName, arguments);
    }

    private static List<string> Tokenize(string commandLine)
    {
        var result = new List<string>();
        var current = new List<char>();
        var inQuotes = false;

        foreach (var character in commandLine)
        {
            if (character == '"')
            {
                inQuotes = !inQuotes;
                continue;
            }

            if (char.IsWhiteSpace(character) && !inQuotes)
            {
                if (current.Count > 0)
                {
                    result.Add(new string(current.ToArray()));
                    current.Clear();
                }

                continue;
            }

            current.Add(character);
        }

        if (current.Count > 0)
        {
            result.Add(new string(current.ToArray()));
        }

        return result;
    }

    public async ValueTask DisposeAsync()
    {
        if (scheduledTaskWorker is not null)
        {
            await scheduledTaskWorker.DisposeAsync();
        }
    }
}
