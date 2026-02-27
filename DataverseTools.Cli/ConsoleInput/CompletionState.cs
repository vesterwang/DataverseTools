internal enum CompletionMode
{
	None,
	Command,
	Argument,
	ArgumentValue
}

internal sealed class CompletionState
{
	public CompletionMode Mode { get; private set; } = CompletionMode.None;
	public string Prefix { get; private set; } = string.Empty;
	public string? CommandName { get; private set; }
	public int Index { get; private set; }
	public IReadOnlyList<string> Matches { get; private set; } = [];
	public string? CurrentSuggestion => Matches.Count > 0 ? Matches[Index] : null;

	public void Set(CompletionMode mode, string prefix, string? commandName, IReadOnlyList<string> matches)
	{
		Mode = mode;
		Prefix = prefix;
		CommandName = commandName;
		Matches = matches;
		Index = 0;
	}

	public void Advance()
	{
		if (Matches.Count == 0)
		{
			return;
		}

		Index = (Index + 1) % Matches.Count;
	}

	public void Reset()
	{
		Mode = CompletionMode.None;
		Prefix = string.Empty;
		CommandName = null;
		Matches = [];
		Index = 0;
	}
}
