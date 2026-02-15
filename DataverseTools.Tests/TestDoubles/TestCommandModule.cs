using DataverseTools.Core.Runtime;

namespace DataverseTools.Tests.TestDoubles;

internal sealed class TestCommandModule(string commandName, Func<CommandContext, IReadOnlyDictionary<string, string>, CancellationToken, Task<int>> handler) : IToolModule
{
    public IEnumerable<IToolCommand> GetCommands()
    {
        yield return new DelegateCommand(commandName, handler);
    }

    private sealed class DelegateCommand(string commandName, Func<CommandContext, IReadOnlyDictionary<string, string>, CancellationToken, Task<int>> handler) : IToolCommand
    {
        public string Name { get; } = commandName;
        public string Description => "test command";
        public string Usage => $"Usage: {Name}";

        public Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            return handler(context, arguments, cancellationToken);
        }
    }
}
