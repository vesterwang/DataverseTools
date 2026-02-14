namespace DataverseTools.Core.Runtime;

public interface IToolCommand
{
    string Name { get; }
    string Description { get; }
    string Category => "General";
    Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken);
}
