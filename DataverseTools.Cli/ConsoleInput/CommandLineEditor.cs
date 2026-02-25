using DataverseTools.Core.Runtime;
using System.Text;

internal sealed class CommandLineEditor
{
	private readonly CommandRuntime _runtime;
	private readonly CommandHistory _commandHistory;
	private readonly CompletionState _completionState = new();

	public CommandLineEditor(CommandRuntime runtime, CommandHistory commandHistory)
	{
		_runtime = runtime;
		_commandHistory = commandHistory;
	}

	public string ReadLine(string prompt)
	{
		Console.Write(prompt);
		var originalTreatControlCAsInput = Console.TreatControlCAsInput;
		Console.TreatControlCAsInput = true;

		try
		{
			var input = new StringBuilder();
			var cursorIndex = 0;
			_completionState.Reset();

			while (true)
			{
				var key = Console.ReadKey(intercept: true);

				if (key.Key == ConsoleKey.Enter)
				{
					Console.WriteLine();
					return input.ToString();
				}

				if (key.Key == ConsoleKey.C && key.Modifiers.HasFlag(ConsoleModifiers.Control))
				{
					Console.WriteLine();
					return string.Empty;
				}

				if (key.Key == ConsoleKey.R && key.Modifiers.HasFlag(ConsoleModifiers.Control))
				{
					HandleReverseSearch(prompt, input, ref cursorIndex);
					continue;
				}

			if (key.Key == ConsoleKey.Backspace)
			{
				if (cursorIndex > 0)
				{
					input.Remove(cursorIndex - 1, 1);
					cursorIndex--;
					_commandHistory.ResetNavigation();
					_completionState.Reset();
					RewriteLine(prompt, input.ToString(), cursorIndex);
				}

				continue;
			}

			if (key.Key == ConsoleKey.Delete)
			{
				if (cursorIndex < input.Length)
				{
					input.Remove(cursorIndex, 1);
					_commandHistory.ResetNavigation();
					_completionState.Reset();
					RewriteLine(prompt, input.ToString(), cursorIndex);
				}

				continue;
			}

			if (key.Key == ConsoleKey.Tab)
			{
				if (ApplyTabCompletion(input))
				{
					_commandHistory.ResetNavigation();
					cursorIndex = input.Length;
					RewriteLine(prompt, input.ToString(), cursorIndex);
				}

				continue;
			}

			if (key.Key == ConsoleKey.UpArrow)
			{
				if (_commandHistory.TryGetPrevious(out var previousCommand))
				{
					input.Clear();
					input.Append(previousCommand);
					_completionState.Reset();
					cursorIndex = input.Length;
					RewriteLine(prompt, input.ToString(), cursorIndex);
				}

				continue;
			}

			if (key.Key == ConsoleKey.DownArrow)
			{
				if (_commandHistory.TryGetNext(out var nextCommand))
				{
					input.Clear();
					input.Append(nextCommand);
					_completionState.Reset();
					cursorIndex = input.Length;
					RewriteLine(prompt, input.ToString(), cursorIndex);
				}

				continue;
			}

			if (key.Key == ConsoleKey.LeftArrow)
			{
				if (cursorIndex > 0)
				{
					cursorIndex--;
					SetCursorPosition(prompt, cursorIndex);
				}

				continue;
			}

			if (key.Key == ConsoleKey.RightArrow)
			{
				if (cursorIndex < input.Length)
				{
					cursorIndex++;
					SetCursorPosition(prompt, cursorIndex);
				}

				continue;
			}

			if (key.Key == ConsoleKey.Home)
			{
				cursorIndex = 0;
				SetCursorPosition(prompt, cursorIndex);
				continue;
			}

			if (key.Key == ConsoleKey.End)
			{
				cursorIndex = input.Length;
				SetCursorPosition(prompt, cursorIndex);
				continue;
			}

				if (!char.IsControl(key.KeyChar))
				{
					input.Insert(cursorIndex, key.KeyChar);
					cursorIndex++;
					_commandHistory.ResetNavigation();
					_completionState.Reset();
					RewriteLine(prompt, input.ToString(), cursorIndex);
				}
			}
		}
		finally
		{
			Console.TreatControlCAsInput = originalTreatControlCAsInput;
		}
	}

	private bool ApplyTabCompletion(StringBuilder input)
	{
		var text = input.ToString();
		var tokens = Tokenize(text);
		var endsWithSpace = text.Length == 0 || char.IsWhiteSpace(text[^1]);

		if (tokens.Count == 0)
		{
			var matches = CommandCompletion.GetCommandMatches(_runtime.RegisteredCommands, string.Empty);
			return ApplyCompletion(matches, string.Empty, CompletionMode.Command, null, input);
		}

		if (tokens.Count == 1 && !endsWithSpace)
		{
			var prefix = tokens[0];
			var matches = CommandCompletion.GetCommandMatches(_runtime.RegisteredCommands, prefix);
			return ApplyCompletion(matches, prefix, CompletionMode.Command, null, input);
		}

		var commandName = tokens[0];
		var command = _runtime.RegisteredCommands.FirstOrDefault(candidate =>
			candidate.Name.Equals(commandName, StringComparison.OrdinalIgnoreCase));

		if (command is null)
		{
			return false;
		}

		var argumentPrefix = string.Empty;
		if (!endsWithSpace)
		{
			argumentPrefix = tokens[^1];
		}

		var normalizedPrefix = argumentPrefix.StartsWith('-') ? argumentPrefix[1..] : argumentPrefix;
		var assignedKeys = GetAssignedArgumentKeys(tokens);
		var argumentMatches = CommandCompletion.GetArgumentMatches(command, normalizedPrefix, assignedKeys)
			.Select(match => $"-{match}")
			.ToArray();

		return ApplyCompletion(argumentMatches, argumentPrefix, CompletionMode.Argument, commandName, input);
	}

	private bool ApplyCompletion(
		IReadOnlyList<string> matches,
		string prefix,
		CompletionMode mode,
		string? commandName,
		StringBuilder input)
	{
		if (matches.Count == 0)
		{
			return false;
		}

		if (!_completionState.Matches.SequenceEqual(matches, StringComparer.OrdinalIgnoreCase)
			|| !string.Equals(_completionState.Prefix, prefix, StringComparison.OrdinalIgnoreCase)
			|| _completionState.Mode != mode
			|| !string.Equals(_completionState.CommandName, commandName, StringComparison.OrdinalIgnoreCase))
		{
			_completionState.Set(mode, prefix, commandName, matches);
		}
		else
		{
			_completionState.Advance();
		}

		var suggestion = _completionState.CurrentSuggestion;
		if (string.IsNullOrWhiteSpace(suggestion))
		{
			return false;
		}

		ReplaceLastToken(input, suggestion);
		return true;
	}

	private static void ReplaceLastToken(StringBuilder input, string replacement)
	{
		if (input.Length == 0)
		{
			input.Append(replacement);
			return;
		}

		if (char.IsWhiteSpace(input[^1]))
		{
			input.Append(replacement);
			return;
		}

		var lastSpaceIndex = -1;
		for (var index = input.Length - 1; index >= 0; index--)
		{
			if (char.IsWhiteSpace(input[index]))
			{
				lastSpaceIndex = index;
				break;
			}
		}

		var startIndex = lastSpaceIndex + 1;
		input.Remove(startIndex, input.Length - startIndex);
		input.Append(replacement);
	}

	private static HashSet<string> GetAssignedArgumentKeys(IReadOnlyList<string> tokens)
	{
		var assigned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		for (var index = 1; index < tokens.Count; index++)
		{
			var token = tokens[index];
			if (!token.StartsWith('-'))
			{
				continue;
			}

			var key = token.TrimStart('-');
			if (string.IsNullOrWhiteSpace(key))
			{
				continue;
			}

			if (index + 1 < tokens.Count && !tokens[index + 1].StartsWith('-'))
			{
				assigned.Add(key);
				index++;
			}
		}

		return assigned;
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

	private static void RewriteLine(string prompt, string input, int cursorIndex)
	{
		Console.Write('\r');
		Console.Write(new string(' ', Console.BufferWidth - 1));
		Console.Write('\r');
		Console.Write(prompt);
		Console.Write(input);
		SetCursorPosition(prompt, cursorIndex);
	}

	private static void SetCursorPosition(string prompt, int cursorIndex)
	{
		var left = Math.Min(prompt.Length + cursorIndex, Console.BufferWidth - 1);
		Console.SetCursorPosition(left, Console.CursorTop);
	}

	private void HandleReverseSearch(string prompt, StringBuilder input, ref int cursorIndex)
	{
		var originalInput = input.ToString();
		var originalCursor = cursorIndex;
		var searchQuery = new StringBuilder();
		var searchIndex = _commandHistory.Count - 1;
		string? match = null;
		var matchIndex = -1;

		void RefreshMatch()
		{
			if (_commandHistory.TryReverseSearch(searchQuery.ToString(), searchIndex, out var found, out var foundIndex))
			{
				match = found;
				matchIndex = foundIndex;
				return;
			}

			match = null;
			matchIndex = -1;
		}

		RefreshMatch();

		while (true)
		{
			RewriteSearchLine(searchQuery.ToString(), match ?? string.Empty);
			var key = Console.ReadKey(intercept: true);

			if (key.Key == ConsoleKey.Enter)
			{
				if (!string.IsNullOrEmpty(match))
				{
					input.Clear();
					input.Append(match);
					cursorIndex = input.Length;
					_commandHistory.ResetNavigation();
					_completionState.Reset();
					RewriteLine(prompt, input.ToString(), cursorIndex);
					return;
				}

				input.Clear();
				input.Append(originalInput);
				cursorIndex = originalCursor;
				RewriteLine(prompt, input.ToString(), cursorIndex);
				return;
			}

			if (key.Key == ConsoleKey.Escape)
			{
				input.Clear();
				input.Append(originalInput);
				cursorIndex = originalCursor;
				RewriteLine(prompt, input.ToString(), cursorIndex);
				return;
			}

			if (key.Key == ConsoleKey.Backspace)
			{
				if (searchQuery.Length > 0)
				{
					searchQuery.Remove(searchQuery.Length - 1, 1);
					searchIndex = _commandHistory.Count - 1;
					RefreshMatch();
				}

				continue;
			}

			if (key.Key == ConsoleKey.R && key.Modifiers.HasFlag(ConsoleModifiers.Control))
			{
				searchIndex = matchIndex > 0 ? matchIndex - 1 : -1;
				RefreshMatch();
				continue;
			}

			if (!char.IsControl(key.KeyChar))
			{
				searchQuery.Append(key.KeyChar);
				searchIndex = _commandHistory.Count - 1;
				RefreshMatch();
			}
		}
	}

	private static void RewriteSearchLine(string query, string match)
	{
		Console.Write('\r');
		Console.Write(new string(' ', Console.BufferWidth - 1));
		Console.Write('\r');
		Console.Write($"(reverse-i-search)`{query}': {match}");
	}
}
