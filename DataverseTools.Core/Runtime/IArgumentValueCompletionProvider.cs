namespace DataverseTools.Core.Runtime;

public interface IArgumentValueCompletionProvider
{
    IEnumerable<string> GetArgumentValueSuggestions(
        CommandContext context,
        string argumentName,
        IReadOnlyDictionary<string, string> assignedArguments,
        string? prefix);
}
