using DataverseTools.Core.Runtime;

namespace DataverseTools.Tests.TestDoubles;

internal sealed class TestCommandModule : IToolModule
{
    private readonly string commandName;
    private readonly Func<CommandContext, IReadOnlyDictionary<string, string>, CancellationToken, Task<int>> handler;
    private readonly bool suppressProgressIndicator;
    private readonly bool requiresActiveEnvironment;

    public TestCommandModule(string commandName, Func<CommandContext, IReadOnlyDictionary<string, string>, CancellationToken, Task<int>> handler, bool suppressProgressIndicator = false, bool requiresActiveEnvironment = true)
    {
        this.commandName = commandName;
        this.handler = handler;
        this.suppressProgressIndicator = suppressProgressIndicator;
        this.requiresActiveEnvironment = requiresActiveEnvironment;
    }

    public IEnumerable<IToolCommand> GetCommands()
    {
        yield return new DelegateCommand(commandName, handler, suppressProgressIndicator, requiresActiveEnvironment);
    }

    private sealed class DelegateCommand(string commandName, Func<CommandContext, IReadOnlyDictionary<string, string>, CancellationToken, Task<int>> handler, bool suppressProgressIndicator, bool requiresActiveEnvironment) : IToolCommand
    {
        public string Name { get; } = commandName;
        public string Description => "test command";
        public string Usage => $"Usage: {Name}";
        public bool SuppressProgressIndicator { get; } = suppressProgressIndicator;
        public bool RequiresActiveEnvironment { get; } = requiresActiveEnvironment;

        public Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            return handler(context, arguments, cancellationToken);
        }
    }
}
