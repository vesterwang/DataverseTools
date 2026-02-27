namespace DataverseTools.Core.Runtime;

public interface IToolCommand
{
    string Name { get; }
    IReadOnlyList<string> Aliases => [];
    string Description { get; }
    string Usage { get; }
    bool SuppressProgressIndicator => false;
    bool RequiresActiveEnvironment => true;
    Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken);
}
