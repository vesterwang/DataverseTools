using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Abstractions;
using System.Diagnostics;

namespace DataverseTools.Core.Runtime;

public sealed class CommandRuntime : IAsyncDisposable
{
    private readonly Dictionary<string, IToolCommand> commands = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IToolCommand> allCommands = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> commandAliases = new(StringComparer.OrdinalIgnoreCase);
    private readonly CommandContext context;
    private readonly TimeSpan progressIndicatorInterval;
    private readonly ScheduledTaskWorker? scheduledTaskWorker;
    private int progressIndicatorPauseCount;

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

        this.progressIndicatorInterval = progressIndicatorInterval ?? TimeSpan.FromSeconds(10);
        context.UnregisterCommandHandler = TryUnregisterCommand;
        context.RegisterCommandHandler = TryRegisterCommand;
        context.IsCommandRegisteredHandler = IsCommandRegistered;
        context.ExecuteCommandLineHandler = ExecuteAsync;
        context.PauseProgressIndicatorHandler = PauseProgressIndicator;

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

    public IReadOnlyList<string> GetArgumentValueMatches(
        IToolCommand command,
        string argumentName,
        IReadOnlyDictionary<string, string> assignedArguments,
        string? prefix)
    {
        return CommandArgumentValueCompletion.GetArgumentValueMatches(context, command, argumentName, assignedArguments, prefix);
    }

    public void RegisterModule(IToolModule module)
    {
        foreach (var command in module.GetCommands())
        {
            allCommands[command.Name] = command;
            if (context.Configuration.DisabledCommands.Any(name => name.Equals(command.Name, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            commands[command.Name] = command;
        }

        RefreshCommandSnapshots();
    }

    private bool TryUnregisterCommand(string commandName)
    {
        var removed = commands.Remove(commandName);
        if (removed)
        {
            RefreshCommandSnapshots();
        }

        return removed;
    }

    private bool TryRegisterCommand(string commandName)
    {
        if (commands.ContainsKey(commandName))
        {
            return true;
        }

        if (!allCommands.TryGetValue(commandName, out var command))
        {
            return false;
        }

        if (context.Configuration.DisabledCommands.Any(name => name.Equals(commandName, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        commands[commandName] = command;
        RefreshCommandSnapshots();
        return true;
    }

    private bool IsCommandRegistered(string commandName)
    {
        return commands.ContainsKey(commandName)
            || commandAliases.ContainsKey(commandName);
    }

    private void RefreshCommandSnapshots()
    {
        commandAliases.Clear();
        foreach (var command in commands.Values)
        {
            foreach (var alias in command.Aliases)
            {
                if (string.IsNullOrWhiteSpace(alias))
                {
                    continue;
                }

                if (commands.ContainsKey(alias) || commandAliases.ContainsKey(alias))
                {
                    continue;
                }

                commandAliases[alias] = command.Name;
            }
        }

        context.Commands = commands.Values.ToArray();
        context.AllCommands = allCommands.Values.ToArray();
    }

    public async Task<int> ExecuteAsync(string commandLine, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
        {
            return 0;
        }

        if (!TryTokenize(commandLine, out var tokens))
        {
            await context.Output.WriteLineAsync("Missing closing single quote in command line.");
            return 1;
        }

        return await ExecuteArgumentsAsync(tokens, cancellationToken);
    }

    public async Task<int> ExecuteArgumentsAsync(IReadOnlyList<string> tokens, CancellationToken cancellationToken)
    {
        var parseResult = Parse(tokens);
        if (parseResult is null)
        {
            return 0;
        }

        var resolvedCommandName = parseResult.Value.commandName;
        if (!commands.TryGetValue(resolvedCommandName, out var command))
        {
            if (commandAliases.TryGetValue(resolvedCommandName, out var aliasedCommandName)
                && commands.TryGetValue(aliasedCommandName, out var aliasedCommand))
            {
                resolvedCommandName = aliasedCommandName;
                command = aliasedCommand;
            }
        }

        if (command is null)
        {
            var candidateNames = commands.Keys.Concat(commandAliases.Keys).Distinct(StringComparer.OrdinalIgnoreCase);
            var matches = FuzzyCommandMatcher.FindMatches(resolvedCommandName, candidateNames);
            if (matches.Count == 1)
            {
                var matchedName = matches[0];
                resolvedCommandName = commandAliases.TryGetValue(matchedName, out var targetName)
                    ? targetName
                    : matchedName;
                command = commands[resolvedCommandName];
                await context.Output.WriteLineAsync($"Unknown command '{parseResult.Value.commandName}'. Did you mean '{resolvedCommandName}'?");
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
                await context.Output.WriteLineAsync($"Unknown command '{parseResult.Value.commandName}'. Run List-Command to list available commands.");
                return 1;
            }
        }

        try
        {
            if (!CommandArgumentValidator.TryValidate(command, parseResult.Value.arguments, parseResult.Value.implicitArguments, out var validationError))
            {
                await context.Output.WriteLineAsync(validationError!);
                return 1;
            }

            await WriteTargetEnvironmentAsync(resolvedCommandName);

            if (command.SuppressProgressIndicator)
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
        var command = commands[commandName];
        if (!command.RequiresActiveEnvironment)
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
            if (Volatile.Read(ref progressIndicatorPauseCount) > 0)
            {
                continue;
            }

            var elapsedSeconds = Math.Floor(stopwatch.Elapsed.TotalSeconds);
            await context.Output.WriteLineAsync($"Processing '{commandName}'... elapsed {elapsedSeconds:0}s");
        }
    }

    private IDisposable PauseProgressIndicator()
    {
        Interlocked.Increment(ref progressIndicatorPauseCount);
        return new ProgressIndicatorPause(this);
    }

    private sealed class ProgressIndicatorPause(CommandRuntime runtime) : IDisposable
    {
        private int disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0)
            {
                Interlocked.Decrement(ref runtime.progressIndicatorPauseCount);
            }
        }
    }

    private static (string commandName, Dictionary<string, string> arguments, HashSet<string>? implicitArguments)? Parse(IReadOnlyList<string> tokens)
    {
        if (tokens.Count == 0)
        {
            return null;
        }

        var commandName = tokens[0];
        var arguments = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string>? implicitArguments = null;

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
                implicitArguments?.Remove(key);
            }
            else
            {
                implicitArguments ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                implicitArguments.Add(key);
            }

            arguments[key] = value;
        }

        return (commandName, arguments, implicitArguments);
    }

    private static bool TryTokenize(string commandLine, out List<string> tokens)
    {
        tokens = [];
        var current = new List<char>();
        char? quote = null;

        for (var index = 0; index < commandLine.Length; index++)
        {
            var character = commandLine[index];
            if (character == quote)
            {
                if (character == '\'' && index + 1 < commandLine.Length && commandLine[index + 1] == '\'')
                {
                    current.Add(character);
                    index++;
                }
                else
                {
                    quote = null;
                }

                continue;
            }

            if (quote is null && (character == '"' || (character == '\'' && current.Count == 0)))
            {
                quote = character;
                continue;
            }

            if (char.IsWhiteSpace(character) && quote is null)
            {
                if (current.Count > 0)
                {
                    tokens.Add(new string(current.ToArray()));
                    current.Clear();
                }

                continue;
            }

            current.Add(character);
        }

        if (quote == '\'')
        {
            return false;
        }

        if (current.Count > 0)
        {
            tokens.Add(new string(current.ToArray()));
        }

        return true;
    }

    public async ValueTask DisposeAsync()
    {
        if (scheduledTaskWorker is not null)
        {
            await scheduledTaskWorker.DisposeAsync();
        }
    }
}
