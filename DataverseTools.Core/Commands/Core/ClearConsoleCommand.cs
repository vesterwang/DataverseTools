using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Core;

public sealed class ClearConsoleCommand : IToolCommand
{
    private readonly IConsoleHost consoleHost;

    public interface IConsoleHost
    {
        void Clear();
    }

    private sealed class SystemConsoleHost : IConsoleHost
    {
        public void Clear()
        {
            Console.Clear();
        }
    }

    public ClearConsoleCommand()
        : this(new SystemConsoleHost())
    {
    }

    public ClearConsoleCommand(IConsoleHost consoleHost)
    {
        this.consoleHost = consoleHost ?? throw new ArgumentNullException(nameof(consoleHost));
    }

    public string Name => "Clear-Console";
    public IReadOnlyList<string> Aliases => ["Clear"];
    public string Description => "Clears the current console output.";
    public string Usage => "Usage: Clear-Console [Clear]";
    public bool RequiresActiveEnvironment => false;

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        if (arguments.Count > 0)
        {
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        try
        {
            consoleHost.Clear();
            return 0;
        }
        catch (Exception exception)
        {
            await context.Output.WriteLineAsync($"Unable to clear console output: {exception.Message}");
            return 1;
        }
    }
}
